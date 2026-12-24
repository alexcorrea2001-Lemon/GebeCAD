using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Datos de un punto tal como se ven y se cambian. <c>Rule</c>: número de regla, <see cref="NoRule"/> o <see cref="OwnRule"/> (escala, pero sin
/// número). <c>NotchType</c>: 0 si no tiene piquete. <c>Corner</c>: esquina o curva; null si no se puede elegir.
/// </summary>
public sealed record PointForm(string Name, int? Number, string Attributes, int Rule, int NotchType, double NotchAngle, bool? Corner)
{
    public const int NoRule = 0;
    public const int OwnRule = -1;
}

/// <summary>Datos de una línea. <c>Label</c> y <c>Fold</c>, solo en las de dentro; <c>SeamMm</c>, solo en las del contorno; <c>OneSide</c> (0.49), solo
/// en las de dentro de una pieza simétrica: va nada más que en la mitad dibujada.</summary>
public sealed record LineForm(string Name, string? Label, double? SeamMm, bool? Fold, bool? OneSide = null);

public sealed record PieceForm(string Name, string Category, string Description);

/// <summary>0.37: leer y cambiar de una vez los datos de un punto, una línea o una pieza. Si no cambia nada, null.</summary>
public static class InfoEdits
{
    private static SequenceCommand? All(string text, List<Func<PatternDocument, ICommand>> steps) => steps.Count == 0 ? null : new SequenceCommand(text, [.. steps]);

    // ---------- Punto ----------

    public static PointForm Read(PatternDocument doc, TrackPoint at)
    {
        var notch = NotchOf(doc, at);
        var (type, angle) = notch is { } n ? (n.Type, n.AngleDeg) : (0, 0.0);
        if (at.PointId is not int id) return new PointForm("", null, "", PointForm.NoRule, type, angle, null);
        var info = doc.InfoOfPoint(id);
        var point = doc.PointOf(id);
        var rule = point.Grade is null ? PointForm.NoRule : doc.RuleNumberOf(id) ?? PointForm.OwnRule;
        return new PointForm(point.Name, info.Number, info.Attributes, rule, type, angle, CornerOf(doc, at));
    }

    private static Notch? NotchOf(PatternDocument doc, TrackPoint at) =>
        at is { PieceId: int piece, NotchIndex: int index } && doc.FindPiece(piece) is { } p && index < p.Notches.Count ? p.Notches[index] : null;

    private static bool? CornerOf(PatternDocument doc, TrackPoint at)
    {
        if (at.PointId is not int id || at.LineId is not int lineId || doc.FindLine(lineId) is not { } line) return null;
        var k = line.PointIds.ToList().IndexOf(id);
        return k <= 0 || k >= line.PointIds.Count - 1 ? null : line.IsCorner(k);
    }

    public static ICommand? Point(PatternDocument doc, TrackPoint at, PointForm form)
    {
        var now = Read(doc, at);
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (at.PointId is int id)
        {
            if (form.Name.Trim() != now.Name) steps.Add(_ => new RenamePointCommand(id, form.Name));
            // N y S mandan en la forma (0.54): poner la letra hace el punto esquina o curva; cambiar la forma a mano quita la que diga lo contrario.
            var letters = PointInfo.Clean(form.Attributes);
            if (letters.Contains('N') && letters.Contains('S')) throw new ArgumentException("N (sin suavizar) y S (suavizar) son contrarias: deja una.");
            if (form.Corner is bool byHand && now.Corner is bool before && byHand != before) letters = letters.Replace(byHand ? "S" : "N", "");
            else if (now.Corner is bool shape && letters.Contains('N') && !now.Attributes.Contains('N') && !shape) form = form with { Corner = true };
            else if (now.Corner is bool shaped && letters.Contains('S') && !now.Attributes.Contains('S') && shaped) form = form with { Corner = false };
            var info = doc.InfoOfPoint(id) with { Number = form.Number, Attributes = letters };
            if (info != doc.InfoOfPoint(id))
            {
                CheckNumber(doc, id, form.Number);
                var infos = OnlyOnes(doc, id, now.Attributes, letters);
                infos[id] = info;
                steps.Add(_ => Put("Datos del punto", infos));
            }
            if (form.Rule != now.Rule)
            {
                if (form.Rule == PointForm.NoRule) steps.Add(_ => new SetGradeCommand(id, null));
                else if (form.Rule == PointForm.OwnRule)
                {
                    if (now.Rule == PointForm.NoRule) throw new ArgumentException("Ese punto no tiene escalado: elige una regla, o escribe lo que crece en «Escalado».");
                    steps.Add(_ => new UnlinkGradeRuleCommand(id));
                }
                else steps.Add(d => GradeRules.Assign(d, [id], form.Rule));
            }
            if (form.Corner is bool corner && now.Corner is bool was && corner != was) steps.Add(d => LineEdits.ToggleCorner(d, at.LineId!.Value, id));
        }
        if (form.NotchType != now.NotchType || (form.NotchType > 0 && Math.Abs(form.NotchAngle - now.NotchAngle) > 1e-9))
        {
            if (at.PieceId is not int piece || at.LineId is not int line || !doc.PieceOf(piece).UsesLine(line)) throw new ArgumentException("Los piquetes van en el contorno de una pieza.");
            if (form.NotchType == 0) steps.Add(_ => new RemoveNotchCommand(piece, at.NotchIndex!.Value));
            else
            {
                AddNotchCommand.CheckStyle(doc, form.NotchType, form.NotchAngle);
                if (now.NotchType > 0) steps.Add(_ => new ChangeNotchCommand(piece, at.NotchIndex!.Value, form.NotchType, form.NotchAngle));
                else steps.Add(d => new AddNotchCommand(piece, line, Polyline.Closest(d.LinePolyline(d.LineOf(line)), at.At).Along, false, form.NotchType, form.NotchAngle));
            }
        }
        return All("Datos del punto", steps);
    }

    /// <summary>Z y R van en un solo punto de la pieza: al ponerlas en otro, el de antes las pierde. F, en dos.</summary>
    private static Dictionary<int, PointInfo> OnlyOnes(PatternDocument doc, int pointId, string before, string letters)
    {
        var infos = new Dictionary<int, PointInfo>();
        foreach (var c in letters.Where(c => !before.Contains(c)))
        {
            var others = c is 'Z' or 'R' or 'F' ? Neighbours(doc, pointId).Where(id => id != pointId && doc.InfoOfPoint(id).Attributes.Contains(c)).ToArray() : [];
            if (c == 'F' && others.Length >= 2) throw new ArgumentException("La orientación va con dos puntos F, y esa pieza ya los tiene: quita antes uno.");
            if (c == 'F') continue;
            foreach (var id in others) infos[id] = (infos.GetValueOrDefault(id) ?? doc.InfoOfPoint(id)) is var info ? info with { Attributes = info.Attributes.Replace(c.ToString(), "") } : info;
        }
        return infos;
    }

    private static ApplyEditCommand Put(string text, Dictionary<int, PointInfo> points) => new(text, _ =>
    {
        var batch = new EditBatch();
        foreach (var (id, info) in points) batch.PointInfos[id] = info;
        return batch;
    });

    /// <summary>Puntos de las piezas en las que está ese punto (en los que su número no se puede repetir).</summary>
    private static HashSet<int> Neighbours(PatternDocument doc, int pointId) =>
        [.. doc.Pieces.Select(p => PointsOf(doc, p)).Where(ids => ids.Contains(pointId)).SelectMany(ids => ids)];

    private static HashSet<int> PointsOf(PatternDocument doc, PieceEntity piece) =>
        [.. piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(l => doc.LineOf(l).PointIds)];

    private static void CheckNumber(PatternDocument doc, int pointId, int? number)
    {
        if (number is not int n) return;
        if (n is < 1 or > PointInfo.MaxNumber) throw new ArgumentException($"El número de punto va de 1 a {PointInfo.MaxNumber}.");
        if (Neighbours(doc, pointId).FirstOrDefault(id => id != pointId && doc.InfoOfPoint(id).Number == n) is var other and not 0)
            throw new ArgumentException($"El número {n} ya lo tiene {doc.PointOf(other).Name} en esa pieza.");
    }

    // ---------- Copiar números de punto ----------

    /// <summary>Copia el número de un punto a otro. Si en la pieza de destino ya lo tenía otro punto, se lo quita.</summary>
    public static ICommand CopyNumber(PatternDocument doc, int from, int to)
    {
        if (doc.InfoOfPoint(from).Number is not int number) throw new ArgumentException("Ese punto no tiene número que copiar.");
        if (from == to) throw new ArgumentException("Elige otro punto.");
        var near = Neighbours(doc, to);
        if (near.Contains(from)) throw new ArgumentException("El número no se puede repetir en la misma pieza: cópialo a otra.");
        var infos = near.Where(id => doc.InfoOfPoint(id).Number == number).ToDictionary(id => id, id => doc.InfoOfPoint(id) with { Number = null });
        infos[to] = doc.InfoOfPoint(to) with { Number = number };
        return Put("Copiar número de punto", infos);
    }

    /// <summary>Copia todos los números del contorno de una pieza a otra, en orden desde los dos puntos de salida.</summary>
    public static ICommand CopyNumbers(PatternDocument doc, int fromPiece, int fromPoint, int toPiece, int toPoint)
    {
        if (fromPiece == toPiece) throw new ArgumentException("Elige otra pieza.");
        var (a, b) = (Around(doc, fromPiece, fromPoint), Around(doc, toPiece, toPoint));
        if (a.Length != b.Length) throw new ArgumentException($"Las dos piezas no tienen los mismos puntos en el contorno ({a.Length} y {b.Length}): copia los números de uno en uno.");
        if (a.All(id => doc.InfoOfPoint(id).Number is null)) throw new ArgumentException("Los puntos de esa pieza no tienen número.");
        return Put("Copiar números de punto", b.Zip(a).ToDictionary(p => p.First, p => doc.InfoOfPoint(p.First) with { Number = doc.InfoOfPoint(p.Second).Number }));
    }

    private static int[] Around(PatternDocument doc, int pieceId, int start)
    {
        var piece = doc.PieceOf(pieceId);
        var ids = Tracking.Points(doc, pieceId, PointFilter.All).Where(t => t.LineId is int l && piece.UsesLine(l)).Select(t => t.PointId).OfType<int>().ToArray();
        var k = Array.IndexOf(ids, start);
        return k >= 0 ? [.. ids.Skip(k), .. ids.Take(k)] : throw new ArgumentException($"El punto de salida tiene que ser del contorno de «{piece.Name}».");
    }

    // ---------- Línea ----------

    public static LineForm ReadLine(PatternDocument doc, int lineId)
    {
        var line = doc.LineOf(lineId);
        var contour = doc.Pieces.FirstOrDefault(p => p.UsesLine(lineId));
        var inner = contour is null ? doc.Pieces.FirstOrDefault(p => p.UsesInternal(lineId)) : null;
        return new LineForm(line.Name ?? "", inner is null ? null : line.Label ?? LineLabels.Default,
            inner is not null && line.Label == LineLabels.Hole ? inner.Style.HoleSeamOf(lineId)
                : contour is null || doc.MirrorEdges(contour).Contains(contour.EdgeIndexOf(lineId)) ? null : contour.SeamMm[contour.EdgeIndexOf(lineId)],
            inner is null || inner.MirrorLineId != 0 ? null : inner.Internals.First(i => i.LineId == lineId).Fold,
            inner is null || inner.MirrorLineId == 0 ? null : inner.Style.OneSide.Contains(lineId));
    }

    public static ICommand? Line(PatternDocument doc, int lineId, LineForm form)
    {
        var now = ReadLine(doc, lineId);
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (LineEntity.ValidateName(form.Name) is { } wrong) throw new ArgumentException(wrong);
        if (form.Name.Trim() != now.Name) steps.Add(d => LineNames.Set(d, lineId, form.Name));
        if (now.Label is not null && form.Label is not null && LineLabels.Clean(form.Label) is var label && label != now.Label)
            steps.Add(_ => new ApplyEditCommand("Etiqueta de línea", d =>
            {
                var batch = new EditBatch();
                batch.ReplacedLines.Add(d.LineOf(lineId).WithLabel(label == LineLabels.Default ? null : label));
                return batch;
            }));
        if (now.SeamMm is double seam && form.SeamMm is double mm && Math.Abs(mm - seam) > 1e-9)
        {
            if (PieceEntity.ValidateSeam(mm) is { } error) throw new ArgumentException(error);
            if (doc.Pieces.FirstOrDefault(p => p.UsesLine(lineId)) is { } piece) steps.Add(_ => new SetSeamCommand(piece.Id, piece.EdgeIndexOf(lineId), mm));
            else if (form.Label == LineLabels.Hole) steps.Add(d => HoleEdits.SetSeam(d, d.Pieces.First(p => p.UsesInternal(lineId)).Id, lineId, mm));
        }
        if (now.Fold is bool fold && form.Fold is bool wanted && wanted != fold)
            steps.Add(_ => new ApplyEditCommand("Línea de lomo", d =>
            {
                var batch = new EditBatch();
                var piece = d.Pieces.First(p => p.UsesInternal(lineId));
                batch.ReplacedPieces.Add(piece.WithInternals([.. piece.Internals.Select(i => i.LineId == lineId ? i with { Fold = wanted } : i)]));
                return batch;
            }));
        if (now.OneSide is bool only && form.OneSide is bool side && side != only)
            steps.Add(d => PieceEdits.OneSide(d, d.Pieces.First(p => p.UsesInternal(lineId)).Id, lineId, side));
        return All("Datos de la línea", steps);
    }

    // ---------- Pieza ----------

    /// <summary>Pone el color de una pieza (null = el que le toque).</summary>
    public static ICommand Color(PatternDocument doc, int pieceId, string? hex)
    {
        doc.PieceOf(pieceId);
        var color = hex is null ? null : Ui.PieceColors.Clean(hex) ?? throw new ArgumentException("Ese color no vale.");
        return new ApplyEditCommand("Color de la pieza", d =>
        {
            var batch = new EditBatch();
            batch.PieceInfos[pieceId] = d.InfoOfPiece(pieceId) with { Color = color };
            return batch;
        });
    }

    public static PieceForm ReadPiece(PatternDocument doc, int pieceId) =>
        new(doc.PieceOf(pieceId).Name, doc.InfoOfPiece(pieceId).Category, doc.InfoOfPiece(pieceId).Description);

    public static ICommand? Piece(PatternDocument doc, int pieceId, PieceForm form)
    {
        if ((PieceEntity.ValidateName(form.Name) ?? PieceInfo.Validate(form.Category, form.Description)) is { } error) throw new ArgumentException(error);
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (form.Name.Trim() != doc.PieceOf(pieceId).Name) steps.Add(_ => new RenamePieceCommand(pieceId, form.Name));
        var info = doc.InfoOfPiece(pieceId) with { Category = form.Category.Trim(), Description = form.Description.Trim() };
        if (info != doc.InfoOfPiece(pieceId))
            steps.Add(_ => new ApplyEditCommand("Datos de la pieza", _ =>
            {
                var batch = new EditBatch();
                batch.PieceInfos[pieceId] = info;
                return batch;
            }));
        return All("Datos de la pieza", steps);
    }
}

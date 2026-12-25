using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Pieza que se quiere sacar de la foto: su nombre, sus lados (el borde del papel, en mm) y el margen que ya lleva cada uno. El borde del papel
/// es la línea de corte y la costura queda por dentro.
/// </summary>
public sealed record PhotoPieceRequest(string Name, IReadOnlyList<TracedSide> Sides, IReadOnlyList<double> SeamsMm)
{
    /// <summary>Lado que va al doblez de la tela (la pieza es media de una simétrica), o null.</summary>
    public int? FoldSide { get; init; }

    /// <summary>Piquetes cortados en el borde.</summary>
    public IReadOnlyList<Vec2> Notches { get; init; } = [];

    /// <summary>La flecha del hilo, de la cola a la punta; la pieza se gira para dejarla horizontal. Null: el hilo de serie.</summary>
    public (Vec2 Start, Vec2 End)? Grain { get; init; }
}

/// <summary>Mete en el patrón las piezas sacadas de una foto (0.50).</summary>
public static class PhotoPattern
{
    private const double GapMm = 50;

    /// <summary>Por cuánto hay que multiplicar para que un lado que sale a <paramref name="measured"/> mida lo que de verdad mide.</summary>
    public static double Correction(double measured, double real)
    {
        if (!(real > 0) || !double.IsFinite(real)) throw new ArgumentException("Escribe lo que mide de verdad ese lado.");
        var factor = real / measured;
        if (factor is < 0.93 or > 1.07)
            throw new ArgumentException($"Se separa mucho de lo que sale en la foto ({measured / 10:0.0} cm). Mira que sea ese lado y que el folio esté bien puesto.");
        return factor;
    }

    /// <summary>A dónde va cada pieza: girada según su hilo y a la derecha de lo que ya hay.</summary>
    public static IReadOnlyList<Affine2> Moves(PatternDocument doc, IReadOnlyList<PhotoPieceRequest> requests)
    {
        var used = doc.PiecesOnTable.SelectMany(p => doc.Whole.PieceCutLine(doc.Whole.PieceOf(p.Id))).Concat(doc.Points.Select(p => p.Position)).ToArray();
        var x = used.Length == 0 ? 0 : used.Max(p => p.X) + GapMm;
        var bottom = used.Length == 0 ? 0 : used.Min(p => p.Y);
        var moves = new List<Affine2>();
        foreach (var r in requests)
        {
            var turn = r.Grain is { } g && g.Start.DistanceTo(g.End) > 1 ? Affine2.Rotation(Vec2.Zero, -Math.Atan2(g.End.Y - g.Start.Y, g.End.X - g.Start.X)) : Affine2.Identity;
            var points = r.Sides.SelectMany(s => s.Points).Select(turn.Apply).ToList();
            // La otra mitad también ocupa.
            if (r.FoldSide is { } f && f >= 0 && f < r.Sides.Count)
            {
                var side = r.Sides[f].Points;
                var mirror = Affine2.Reflection(turn.Apply(side[0]), turn.Apply(side[^1]));
                points.AddRange([.. points.Select(mirror.Apply)]);
            }
            var move = turn.Then(Affine2.Translation(new Vec2(x - points.Min(p => p.X), bottom - points.Min(p => p.Y))));
            moves.Add(move);
            x += points.Max(p => p.X) - points.Min(p => p.X) + GapMm;
        }
        return moves;
    }

    public static ICommand Create(IReadOnlyList<PhotoPieceRequest> requests)
    {
        if (requests.Count == 0) throw new ArgumentException("Elige al menos una pieza.");
        IReadOnlyList<Affine2>? moves = null;
        return new SequenceCommand(requests.Count == 1 ? "Pieza desde una foto" : "Piezas desde una foto",
            [.. requests.Select((r, i) => (Func<PatternDocument, ICommand>)(d => One(r, (moves ??= Moves(d, requests))[i])))]);
    }

    /// <summary>
    /// La pieza con las curvas tan pegadas al papel como se pueda: si al meter el margen la costura se cruzara (ondas del borde más cerradas que el
    /// margen), se siguen un poco menos. Se prueba en un patrón aparte.
    /// </summary>
    internal static SequenceCommand One(PhotoPieceRequest request, Affine2 move)
    {
        foreach (var loose in new[] { 1.0, 1.7, 3, 5 })
        {
            var trial = new PatternDocument();
            One(request, move, loose).Do(trial);
            var sew = trial.PieceSewLine(trial.Pieces[0]);
            if (!PieceCheck.SelfCrossing(sew[0].NearlyEquals(sew[^1]) ? sew : [.. sew, sew[0]])) return One(request, move, loose);
        }
        return One(request, move, 1);
    }

    private static SequenceCommand One(PhotoPieceRequest request, Affine2 move, double loose)
    {
        var name = request.Name.Trim();
        if (PieceEntity.ValidateName(name) is { } bad) throw new ArgumentException(bad);
        var n = request.Sides.Count;
        if (request.SeamsMm.Count != n) throw new ArgumentException("Falta el margen de algún lado.");
        double[] seams = [.. request.SeamsMm.Select((s, i) => i == request.FoldSide ? 0 : s)];
        foreach (var s in seams) if (PieceEntity.ValidateSeam(s) is { } wrong) throw new ArgumentException(wrong);

        var plan = SeamInside.Plan(request.Sides, seams);
        foreach (var side in plan.Refused) seams[side] = 0;
        // Los lados que son solo la punta de una esquina no llevan línea: su forma la pone la esquina del margen.
        int[] kept = [.. Enumerable.Range(0, n).Where(i => plan.Paths[i] is not null)];

        var outward = Polygon.SignedArea([.. request.Sides.SelectMany(s => s.Points.Skip(1))]) > 0 ? -1 : 1;

        // Las esquinas las comparten dos lados; las curvas, con los puntos justos.
        var points = new List<Vec2>();
        var lines = new List<(LineKind, IReadOnlyList<VertexRef>, IReadOnlyCollection<int>)>();
        foreach (var i in kept) points.Add(move.Apply(plan.Paths[i]![0]));
        for (var k = 0; k < kept.Length; k++)
        {
            var i = kept[k];
            var path = plan.Paths[i]!;
            var middle = new List<int>();
            if (request.Sides[i].Drawn is { } drawn)
                foreach (var p in drawn.Skip(1).SkipLast(1))
                {
                    middle.Add(points.Count);
                    points.Add(move.Apply(p));
                }
            else if (!request.Sides[i].IsStraight && path.Count > 2)
                // El borde cortado a mano tiembla más que una raya: se sigue un poco menos, pero es él lo que se ha medido, no la costura.
                foreach (var p in (request.Sides[i].Seam is null ? CurvePoints.Fit(path, 1.5 * loose, true, request.Sides[i].Points, outward * seams[i]) : CurvePoints.Fit(path, loose, true)).Skip(1).SkipLast(1))
                {
                    middle.Add(points.Count);
                    points.Add(move.Apply(p));
                }
            lines.Add((middle.Count == 0 ? LineKind.Straight : LineKind.Curve, [VertexRef.New(k), .. middle.Select(VertexRef.New), VertexRef.New((k + 1) % kept.Length)], []));
        }
        var draw = AddGeometryCommand.WithCorners(points, lines, "Contorno");
        CreatePieceCommand? create = null;
        var steps = new List<Func<PatternDocument, ICommand>>
        {
            _ => draw,
            _ => create = new CreatePieceCommand(draw.CreatedLineIds, name, 0),
        };
        for (var i = 0; i < kept.Length; i++)
        {
            var (line, seam) = (i, seams[kept[i]]);
            if (seam > 0) steps.Add(d => new SetSeamCommand(create!.CreatedId, d.PieceOf(create.CreatedId).EdgeIndexOf(draw.CreatedLineIds[line]), seam));
        }
        for (var i = 0; i < kept.Length; i++)
        {
            var (before, after) = (i, (i + 1) % kept.Length);
            if (seams[kept[before]] <= 0 || seams[kept[after]] <= 0) continue;
            // Si el borde no enseña una punta aparte, tiene que casar bastante mejor para no ser la esquina de siempre.
            var better = (kept[before] + 1) % n == kept[after] ? 2 : 0.7;
            List<Vec2> paper = [];
            for (var side = kept[before]; ; side = (side + 1) % n)
            {
                paper.AddRange(request.Sides[side].Points.Skip(paper.Count == 0 ? 0 : 1).Select(move.Apply));
                if (side == kept[after]) break;
            }
            steps.Add(d => Corner(d, d.PieceOf(create!.CreatedId), draw.CreatedLineIds[before], draw.CreatedLineIds[after], paper, better));
        }
        if (request.Grain is { } grain) steps.Add(_ => new SetGrainCommand(create!.CreatedId, move.Apply(grain.Start), move.Apply(grain.End)));
        for (var i = 0; i < request.Notches.Count; i++)
        {
            // Dos pegados son el mismo.
            var at = request.Notches[i];
            if (!request.Notches.Take(i).Any(o => o.DistanceTo(at) < 2)) steps.Add(d => Notch(d, create!.CreatedId, move.Apply(at)));
        }
        if (request.FoldSide is { } fold) steps.Add(d => PieceEdits.MakeMirrored(d, create!.CreatedId, draw.CreatedLineIds[Array.IndexOf(kept, fold)], MirrorNotches.None));
        return new SequenceCommand("Pieza desde una foto", [.. steps]);
    }

    /// <summary>La forma de esquina del margen que mejor casa con el papel cortado: en espejo, biselada… o la de siempre.</summary>
    private static SetCornersCommand Corner(PatternDocument d, PieceEntity piece, int before, int after, IReadOnlyList<Vec2> paper, double better)
    {
        var ends = d.LineOf(before).PointIds;
        var corner = d.LineOf(after).PointIds.First(p => p == ends[0] || p == ends[^1]);
        var at = d.PointOf(corner).Position;
        // Solo cuenta lo de alrededor de la esquina.
        var reach = 3.2 * Math.Max(piece.SeamMm[piece.EdgeIndexOf(before)], piece.SeamMm[piece.EdgeIndexOf(after)]);
        Vec2[] near = [.. PaperFinder.Even([.. paper, .. paper.Reverse()], 1).Where(p => p.DistanceTo(at) < reach)];
        double Apart(SeamCorner shape)
        {
            var cut = d.PieceCutLine(piece.WithStyle(piece.Style.With(shape)));
            Vec2[] ring = [.. cut, cut[0]];
            var there = near.Max(p => Polyline.Closest(ring, p).Distance);
            var back = PaperFinder.Even(cut, 1).Where(p => p.DistanceTo(at) < reach * 0.8).Select(p => Polyline.Closest(paper, p).Distance).DefaultIfEmpty(0).Max();
            return Math.Max(there, back);
        }
        var plain = new SeamCorner(corner, CornerKind.Regular);
        if (near.Length == 0) return new SetCornersCommand(piece.Id, [plain]);
        SeamCorner[] shapes = [new(corner, CornerKind.Mirrored, LineId: before), new(corner, CornerKind.Mirrored, LineId: after), new(corner, CornerKind.Slant)];
        var best = shapes.Where(s => d.CornerWorks(piece, s)).Select(s => (Shape: s, Apart: Apart(s))).OrderBy(s => s.Apart).FirstOrDefault();
        return new SetCornersCommand(piece.Id, [best.Shape.PointId == corner && best.Apart < Apart(plain) - better ? best.Shape : plain]);
    }

    private static ICommand Notch(PatternDocument d, int pieceId, Vec2 at)
    {
        var near = d.PieceOf(pieceId).Edges.Select(e => (e.LineId, Hit: Polyline.Closest(d.LinePolyline(d.LineOf(e.LineId)), at))).MinBy(x => x.Hit.Distance);
        return new AddNotchCommand(pieceId, near.LineId, near.Hit.Along);
    }
}

using System.Globalization;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Output;

/// <summary>Qué es cada trazo de la salida (para el plotter, la impresora y el DXF).</summary>
public enum PlotKind
{
    Cut,
    Sew,
    Internal,
    Grain,
    Notch,
    Drill,
    Frame,
}

public sealed record PlotPath(PlotKind Kind, IReadOnlyList<Vec2> Points, bool Closed);

public sealed record PlotText(Vec2 At, string Text, double HeightMm);

/// <summary>Lo que se va a sacar a escala real, en mm: trazos y textos.</summary>
public sealed record PlotSheet(IReadOnlyList<PlotPath> Paths, IReadOnlyList<PlotText> Texts)
{
    /// <summary>Rectángulo de los trazos (los textos van dentro de las piezas).</summary>
    public (Vec2 Min, Vec2 Max) Bounds
    {
        get
        {
            var all = Paths.SelectMany(p => p.Points).ToArray();
            if (all.Length == 0) return (Vec2.Zero, Vec2.Zero);
            return (new Vec2(all.Min(p => p.X), all.Min(p => p.Y)), new Vec2(all.Max(p => p.X), all.Max(p => p.Y)));
        }
    }
}

/// <summary>Prepara el patrón o la marcada para sacarlos a escala real (0.22).</summary>
public static class Plotting
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Piezas de la mesa en una talla: corte, costura, líneas internas, hilo, piquetes, taladros y textos.</summary>
    public static PlotSheet FromPattern(PatternDocument doc, int sizeIndex)
    {
        var sized = doc.ForSize(sizeIndex);
        var paths = new List<PlotPath>();
        var texts = new List<PlotText>();
        foreach (var piece in sized.PiecesOnTable)
        {
            IReadOnlyList<Vec2> cut;
            try
            {
                cut = sized.PieceCutLine(piece);
            }
            catch (ArgumentException)
            {
                continue;
            }
            paths.Add(new PlotPath(PlotKind.Cut, cut, true));
            if (piece.SeamMm.Any(s => s > 0)) paths.Add(new PlotPath(PlotKind.Sew, sized.PieceSewLine(piece), true));
            foreach (var i in piece.Internals)
                if (sized.FindLine(i.LineId) is { } l) paths.Add(new PlotPath(PlotKind.Internal, sized.LinePolyline(l), false));
            paths.AddRange(Grain(piece.GrainStart, piece.GrainEnd));
            foreach (var n in piece.Notches)
            {
                try
                {
                    foreach (var line in sized.NotchLines(piece, n)) paths.Add(new PlotPath(PlotKind.Notch, line, false));
                }
                catch (ArgumentException)
                {
                }
            }
            foreach (var n in sized.CornerNotches(piece))
                foreach (var line in n.Lines) paths.Add(new PlotPath(PlotKind.Notch, line, false));
            foreach (var d in piece.Drills) paths.AddRange(Cross(d.Position, Math.Max(d.DiameterMm, 3)));
            foreach (var id in sized.MarksOf(piece))
            {
                var x = sized.PointOf(id).Position;
                paths.Add(new PlotPath(PlotKind.Internal, [x + new Vec2(-3, -3), x + new Vec2(3, 3)], false));
                paths.Add(new PlotPath(PlotKind.Internal, [x + new Vec2(-3, 3), x + new Vec2(3, -3)], false));
            }
            var c = Polygon.Centroid(sized.PieceSewLine(piece));
            texts.Add(new PlotText(c, piece.Name, 12));
            var extra = $"Talla {doc.Sizes.Names[sizeIndex]}" + (GebeCAD.Core.Production.Cutting.Label(doc, piece) is { } cutText ? " · " + cutText : "");
            texts.Add(new PlotText(c - new Vec2(0, 18), extra, 7));
            foreach (var a in piece.Annotations) texts.Add(new PlotText(a.Position, doc.AnnotationText(piece, a), a.HeightMm));
        }
        return new PlotSheet(paths, texts);
    }

    /// <summary>Marcada: marco de la tela (largo usado × ancho), las piezas colocadas con su nombre y el código.</summary>
    public static PlotSheet FromMarker(PatternDocument doc, Marker m)
    {
        var paths = new List<PlotPath>();
        var texts = new List<PlotText>();
        var length = Math.Max(MarkerGeometry.Length(doc, m), 1);
        paths.Add(new PlotPath(PlotKind.Frame, [new Vec2(0, 0), new Vec2(length, 0), new Vec2(length, m.FabricWidthMm), new Vec2(0, m.FabricWidthMm)], true));
        foreach (var p in MarkerGeometry.ValidPlacements(doc, m))
        {
            var shape = MarkerGeometry.PlacedShape(doc, p);
            paths.Add(new PlotPath(PlotKind.Cut, shape, true));
            var name = doc.FindPiece(p.Instance.PieceId)!.Name;
            texts.Add(new PlotText(Polygon.Centroid(shape), $"{name} · {doc.Sizes.Names[p.Instance.SizeIndex]}", 10));
        }
        var title = (m.Options.Code.Length > 0 ? m.Options.Code + " · " : "") + $"ancho {(m.FabricWidthMm / 10).ToString("0.#", Es)} cm · largo {(length / 10).ToString("0.#", Es)} cm";
        texts.Add(new PlotText(new Vec2(0, -15), title, 8));
        return new PlotSheet(paths, texts);
    }

    /// <summary>Hilo: línea con flecha en los dos extremos.</summary>
    private static IEnumerable<PlotPath> Grain(Vec2 a, Vec2 b)
    {
        yield return new PlotPath(PlotKind.Grain, [a, b], false);
        var d = b - a;
        if (d.Length < 1e-6) yield break;
        var u = d.Normalized();
        var n = new Vec2(-u.Y, u.X);
        foreach (var (tip, dir) in new[] { (b, u), (a, u * -1) })
            yield return new PlotPath(PlotKind.Grain, [tip - dir * 8 + n * 4, tip, tip - dir * 8 - n * 4], false);
    }

    private static IEnumerable<PlotPath> Cross(Vec2 c, double size)
    {
        yield return new PlotPath(PlotKind.Drill, [c - new Vec2(size, 0), c + new Vec2(size, 0)], false);
        yield return new PlotPath(PlotKind.Drill, [c - new Vec2(0, size), c + new Vec2(0, size)], false);
    }
}

/// <summary>Plotter: HP-GL con 40 unidades por mm (la escala de los plotters), con el origen en la esquina de abajo.</summary>
public static class Hpgl
{
    public const double UnitsPerMm = 40;

    public static string Write(PlotSheet sheet)
    {
        var (min, _) = sheet.Bounds;
        string P(Vec2 v) => $"{Math.Round((v.X - min.X) * UnitsPerMm).ToString(CultureInfo.InvariantCulture)},{Math.Round((v.Y - min.Y) * UnitsPerMm).ToString(CultureInfo.InvariantCulture)}";
        var sb = new System.Text.StringBuilder("IN;SP1;");
        foreach (var path in sheet.Paths)
        {
            if (path.Points.Count < 2) continue;
            sb.Append("PU").Append(P(path.Points[0])).Append(';');
            foreach (var v in path.Points.Skip(1)) sb.Append("PD").Append(P(v)).Append(';');
            if (path.Closed) sb.Append("PD").Append(P(path.Points[0])).Append(';');
        }
        foreach (var t in sheet.Texts)
        {
            var w = (t.HeightMm * 0.06).ToString("0.###", CultureInfo.InvariantCulture);
            var h = (t.HeightMm * 0.1).ToString("0.###", CultureInfo.InvariantCulture);
            var text = new string(t.Text.Select(c => c < 32 || c == ';' ? ' ' : c).ToArray());
            sb.Append("PU").Append(P(t.At)).Append(";SI").Append(w).Append(',').Append(h).Append(";LB").Append(text).Append('\u0003');
        }
        sb.Append("PU;SP0;");
        return sb.ToString();
    }
}

/// <summary>Una hoja de la impresión partida: fila, columna y el trozo de patrón que lleva (mm).</summary>
public readonly record struct PrintTile(int Row, int Col, Vec2 Origin, double WidthMm, double HeightMm);

/// <summary>Parte lo que se imprime a escala real en hojas que se pegan (con un solape para pegarlas).</summary>
public static class PrintTiles
{
    public static IReadOnlyList<PrintTile> Layout(Vec2 min, Vec2 max, double pageWidthMm, double pageHeightMm, double overlapMm)
    {
        if (pageWidthMm <= overlapMm + 10 || pageHeightMm <= overlapMm + 10) throw new ArgumentException("La hoja es demasiado pequeña para el solape.");
        var (w, h) = (Math.Max(max.X - min.X, 1), Math.Max(max.Y - min.Y, 1));
        var (stepX, stepY) = (pageWidthMm - overlapMm, pageHeightMm - overlapMm);
        var cols = Math.Max(1, (int)Math.Ceiling((w - overlapMm) / stepX - 1e-9));
        var rows = Math.Max(1, (int)Math.Ceiling((h - overlapMm) / stepY - 1e-9));
        var tiles = new List<PrintTile>();
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < cols; c++)
                tiles.Add(new PrintTile(r, c, new Vec2(min.X + c * stepX, min.Y + r * stepY), pageWidthMm, pageHeightMm));
        return tiles;
    }
}

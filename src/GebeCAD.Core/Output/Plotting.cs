using System.Globalization;
using GebeCAD.Core.Geometry;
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

    /// <summary>Unión de un punto con el mismo punto de las demás tallas (0.41).</summary>
    Guide,
}

public sealed record PlotPath(PlotKind Kind, IReadOnlyList<Vec2> Points, bool Closed);

/// <summary>Texto centrado en <c>At</c>, con el alto de sus letras (mm) y girado <c>AngleDeg</c> desde la horizontal.</summary>
public sealed record PlotText(Vec2 At, string Text, double HeightMm, double AngleDeg = 0)
{
    /// <summary>Ancho que ocupa cada letra respecto a su alto (contando el hueco entre letras).</summary>
    public const double LetterWidth = 0.6;

    public double WidthMm => Text.Length * HeightMm * LetterWidth;

    /// <summary>Rectángulo que ocupa, ya girado.</summary>
    public (Vec2 Min, Vec2 Max) Box()
    {
        var r = AngleDeg * Math.PI / 180;
        var (c, s) = (Math.Abs(Math.Cos(r)), Math.Abs(Math.Sin(r)));
        var half = new Vec2(WidthMm * c + HeightMm * s, WidthMm * s + HeightMm * c) * 0.5;
        return (At - half, At + half);
    }
}

/// <summary>Lo que se va a sacar a escala real, en mm: trazos y textos.</summary>
public sealed record PlotSheet(IReadOnlyList<PlotPath> Paths, IReadOnlyList<PlotText> Texts)
{
    /// <summary>Rectángulo de todo, textos incluidos (si no, el plotter cortaría los que van por fuera).</summary>
    public (Vec2 Min, Vec2 Max) Bounds => PlotDrawing.BoundsOf(Paths, Texts);
}

/// <summary>Trazos comunes al patrón y a la marcada.</summary>
public static class PlotDrawing
{
    internal static (Vec2 Min, Vec2 Max) BoundsOf(IEnumerable<PlotPath> paths, IEnumerable<PlotText> texts)
    {
        var (min, max) = (new Vec2(double.MaxValue, double.MaxValue), new Vec2(double.MinValue, double.MinValue));
        void Add(Vec2 p)
        {
            min = new Vec2(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y));
            max = new Vec2(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y));
        }
        foreach (var path in paths)
            foreach (var p in path.Points) Add(p);
        foreach (var t in texts)
        {
            var (a, b) = t.Box();
            Add(a);
            Add(b);
        }
        return min.X > max.X ? (Vec2.Zero, Vec2.Zero) : (min, max);
    }

    /// <summary>
    /// Lo que lleva la pieza además del corte, en una talla (<paramref name="sized"/>, de <see cref="PatternDocument.ForSize"/>): costura, líneas de
    /// dentro, hilo, piquetes, taladros y puntos marcados.
    /// </summary>
    public static IReadOnlyList<PlotPath> Details(PatternDocument sized, PieceEntity piece)
    {
        var paths = new List<PlotPath>();
        if (piece.SeamMm.Any(s => s > 0)) paths.Add(new PlotPath(PlotKind.Sew, sized.PieceSewLine(piece), true));
        // Los huecos se cortan; su costura va por fuera.
        var holes = sized.HolesOf(piece);
        foreach (var h in holes)
        {
            paths.Add(new PlotPath(PlotKind.Cut, h.Cut, true));
            if (!ReferenceEquals(h.Cut, h.Sew)) paths.Add(new PlotPath(PlotKind.Sew, h.Sew, true));
        }
        foreach (var i in piece.Internals.Where(i => holes.All(h => !h.LineIds.Contains(i.LineId))))
            if (sized.FindLine(i.LineId) is { } l) paths.Add(new PlotPath(PlotKind.Internal, sized.LinePolyline(l), false));
        foreach (var id in sized.MarksOf(piece))
        {
            var x = sized.PointOf(id).Position;
            paths.Add(new PlotPath(PlotKind.Internal, [x + new Vec2(-3, -3), x + new Vec2(3, 3)], false));
            paths.Add(new PlotPath(PlotKind.Internal, [x + new Vec2(-3, 3), x + new Vec2(3, -3)], false));
        }
        paths.AddRange(Grain(piece.GrainStart, piece.GrainEnd));
        foreach (var n in piece.Notches)
        {
            try
            {
                foreach (var line in sized.NotchLines(piece, n)) paths.Add(new PlotPath(PlotKind.Notch, line, false));
            }
            catch (ArgumentException)
            {
                // Un piquete que en esta talla no tiene dónde ir no se dibuja; el resto de la pieza sale.
            }
        }
        foreach (var n in sized.CornerNotches(piece))
            foreach (var line in n.Lines) paths.Add(new PlotPath(PlotKind.Notch, line, false));
        foreach (var d in piece.Drills) paths.AddRange(Cross(d.Position, Math.Max(d.DiameterMm, 3)));
        return paths;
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

    /// <summary>
    /// Escribe unas líneas dentro de una pieza ya colocada. En el centro van donde hay más sitio (en vertical si la pieza es una tira) y las letras se
    /// achican para caber; junto al hilo van en su dirección, por encima de él.
    /// </summary>
    internal static IReadOnlyList<PlotText> Label(IReadOnlyList<Vec2> outline, IReadOnlyList<(string Text, double HeightMm)> lines, (Vec2 From, Vec2 To)? alongGrain, (Vec2 From, Vec2 To)? avoid)
    {
        if (lines.Count == 0 || outline.Count < 3) return [];
        const double leading = 1.5, smallest = 3;
        var block = lines.Sum(l => l.HeightMm * leading);
        var widest = lines.Max(l => l.Text.Length * l.HeightMm * PlotText.LetterWidth);
        Vec2 center, dir;
        double room, depth;
        if (alongGrain is { } grain && (grain.To - grain.From).Length > 1e-6)
        {
            dir = Readable((grain.To - grain.From).Normalized());
            var up = new Vec2(-dir.Y, dir.X);
            var mid = (grain.From + grain.To) * 0.5;
            (room, depth) = ((grain.To - grain.From).Length, Chord(outline, mid + up * 0.01, up).To * 0.9);
            var fit = Fit();
            center = mid + up * (block * fit / 2 + 5 * fit);
            return Write(fit);
        }
        center = Polygon.Contains(outline, Polygon.Centroid(outline)) ? Polygon.Centroid(outline) : Inside(outline);
        var (across, down) = (Chord(outline, center, new Vec2(1, 0)), Chord(outline, center, new Vec2(0, 1)));
        var (width, height) = (across.To - across.From, down.To - down.From);
        var standing = height > width * 1.5 && widest > width * 0.9;
        dir = standing ? new Vec2(0, 1) : new Vec2(1, 0);
        center += new Vec2((across.From + across.To) / 2, standing ? (down.From + down.To) / 2 : 0);
        (room, depth) = standing ? (height * 0.9, width * 0.9) : (width * 0.9, height * 0.9);
        var scale = Fit();
        // Que el hilo no pase por encima de las letras, si hay sitio para apartarlas.
        if (avoid is { } g && (g.To - g.From).Length > 1e-6)
        {
            var along = (g.To - g.From).Normalized();
            var up = new Vec2(-dir.Y, dir.X);
            if (Math.Abs(along.X * up.X + along.Y * up.Y) < 0.1)
            {
                var off = (center - g.From).X * up.X + (center - g.From).Y * up.Y;
                var need = block * scale / 2 + 4;
                if (Math.Abs(off) < need)
                {
                    var moved = center + up * (need - off);
                    var corners = new[] { -1, 1 }.SelectMany(i => new[] { -1, 1 }.Select(j => moved + dir * (i * widest * scale / 2) + up * (j * block * scale / 2)));
                    if (corners.All(c => Polygon.Contains(outline, c))) center = moved;
                }
            }
        }
        return Write(scale);

        double Fit() => Math.Min(1, Math.Min(widest > 0 ? room / widest : 1, depth / block));

        IReadOnlyList<PlotText> Write(double k)
        {
            var next = new Vec2(dir.Y, -dir.X);
            var at = -block * k / 2;
            var texts = new List<PlotText>();
            foreach (var (text, h) in lines)
            {
                var step = h * leading * k;
                texts.Add(new PlotText(center + next * (at + step / 2), text, Math.Max(h * k, smallest), Math.Atan2(dir.Y, dir.X) * 180 / Math.PI));
                at += step;
            }
            return texts;
        }
    }

    /// <summary>La misma dirección, en el sentido en que se lee (de izquierda a derecha, o de abajo arriba).</summary>
    private static Vec2 Readable(Vec2 d) => d.X < -1e-9 || (Math.Abs(d.X) <= 1e-9 && d.Y < 0) ? d * -1 : d;

    /// <summary>Lo que hay libre desde un punto de dentro hacia atrás (negativo) y hacia delante en una dirección, hasta el borde.</summary>
    private static (double From, double To) Chord(IReadOnlyList<Vec2> outline, Vec2 from, Vec2 dir)
    {
        var (back, front) = (double.NegativeInfinity, double.PositiveInfinity);
        for (var i = 0; i < outline.Count; i++)
        {
            var (a, b) = (outline[i] - from, outline[(i + 1) % outline.Count] - from);
            var (sa, sb) = (dir.X * a.Y - dir.Y * a.X, dir.X * b.Y - dir.Y * b.X);
            if (sa > 0 == sb > 0) continue;
            var p = a + (b - a) * (sa / (sa - sb));
            var t = p.X * dir.X + p.Y * dir.Y;
            if (t >= 0) front = Math.Min(front, t);
            else back = Math.Max(back, t);
        }
        return (double.IsInfinity(back) ? 0 : back, double.IsInfinity(front) ? 0 : front);
    }

    /// <summary>Un punto de dentro cuando el centro cae fuera (piezas en forma de L o de luna): la mitad del tramo más largo a media altura.</summary>
    private static Vec2 Inside(IReadOnlyList<Vec2> outline)
    {
        var (min, max) = BoundsOf([new PlotPath(PlotKind.Cut, outline, true)], []);
        (Vec2 Point, double Width) best = (outline[0], 0);
        for (var k = 1; k < 8; k++)
        {
            var y = min.Y + (max.Y - min.Y) * k / 8 + 0.0137;
            var xs = new List<double>();
            for (var i = 0; i < outline.Count; i++)
            {
                var (a, b) = (outline[i], outline[(i + 1) % outline.Count]);
                if (a.Y > y != b.Y > y) xs.Add(a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y));
            }
            xs.Sort();
            for (var i = 0; i + 1 < xs.Count; i += 2)
                if (xs[i + 1] - xs[i] > best.Width) best = (new Vec2((xs[i] + xs[i + 1]) / 2, y), xs[i + 1] - xs[i]);
        }
        return best.Point;
    }

    /// <summary>La línea a trazos (de <paramref name="dash"/> mm con <paramref name="gap"/> mm de hueco).</summary>
    public static IEnumerable<IReadOnlyList<Vec2>> Dashes(IReadOnlyList<Vec2> line, double dash, double gap)
    {
        var piece = new List<Vec2> { line[0] };
        var (drawing, left) = (true, dash);
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var (a, b) = (line[i], line[i + 1]);
            var length = (b - a).Length;
            var at = 0.0;
            while (length - at > left)
            {
                at += left;
                var p = a + (b - a) * (at / length);
                if (drawing)
                {
                    piece.Add(p);
                    yield return piece;
                }
                piece = [p];
                (drawing, left) = (!drawing, drawing ? gap : dash);
            }
            left -= length - at;
            if (drawing) piece.Add(b);
        }
        if (drawing && piece.Count > 1) yield return piece;
    }
}

/// <summary>Plotter: HP-GL con 40 unidades por mm (la escala de los plotters), con el origen en la esquina de abajo.</summary>
public static class Hpgl
{
    public const double UnitsPerMm = 40;

    public static string Write(PlotSheet sheet)
    {
        var (min, _) = sheet.Bounds;
        string N(double v) => (Math.Round(v * UnitsPerMm) + 0.0).ToString(CultureInfo.InvariantCulture); // el + 0 quita el «-0»
        string P(Vec2 v) => $"{N(v.X - min.X)},{N(v.Y - min.Y)}";
        string F(double v) => (Math.Abs(v) < 5e-5 ? 0 : v).ToString("0.####", CultureInfo.InvariantCulture);
        var sb = new System.Text.StringBuilder("IN;SP1;");
        void Stroke(IReadOnlyList<Vec2> line)
        {
            sb.Append("PU").Append(P(line[0])).Append(';');
            foreach (var v in line.Skip(1)) sb.Append("PD").Append(P(v)).Append(';');
        }
        foreach (var path in sheet.Paths)
        {
            if (path.Points.Count < 2) continue;
            IReadOnlyList<Vec2> line = path.Closed ? [.. path.Points, path.Points[0]] : path.Points;
            // La costura y las guías van a trazos dibujados uno a uno: así salen igual en cualquier plotter.
            if (path.Kind is PlotKind.Sew or PlotKind.Guide)
                foreach (var dash in PlotDrawing.Dashes(line, 8, 4)) Stroke(dash);
            else Stroke(line);
        }
        var direction = "";
        foreach (var t in sheet.Texts)
        {
            // La letra empieza abajo a la izquierda: media palabra atrás y media letra abajo desde su centro. Cada letra ocupa vez y media su ancho.
            var r = t.AngleDeg * Math.PI / 180;
            var u = new Vec2(Math.Cos(r), Math.Sin(r));
            var start = t.At - u * (t.WidthMm / 2) - new Vec2(-u.Y, u.X) * (t.HeightMm / 2);
            var turn = $"DI{F(u.X)},{F(u.Y)};";
            if (turn != direction && !(direction.Length == 0 && t.AngleDeg == 0)) sb.Append(direction = turn);
            var text = new string(t.Text.Select(c => c < 32 || c == ';' ? ' ' : c).ToArray());
            sb.Append("PU").Append(P(start)).Append(";SI").Append(F(t.HeightMm * PlotText.LetterWidth / 1.5 / 10)).Append(',').Append(F(t.HeightMm / 10)).Append(";LB").Append(text).Append('\u0003');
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

    /// <summary>Hojas de lo que se saca en ese papel, sin las que quedarían en blanco (0.41).</summary>
    public static IReadOnlyList<PrintTile> For(PlotSheet sheet, PaperPage page)
    {
        if (sheet.Paths.Count == 0 && sheet.Texts.Count == 0) return [];
        var (min, max) = sheet.Bounds;
        var air = new Vec2(PaperPage.AirMm, PaperPage.AirMm);
        return Used(sheet, Layout(min - air, max + air, page.WidthMm, page.HeightMm - PaperPage.FooterMm, PaperPage.OverlapMm));
    }

    /// <summary>Solo las hojas por las que pasa algún trazo o texto.</summary>
    public static IReadOnlyList<PrintTile> Used(PlotSheet sheet, IReadOnlyList<PrintTile> tiles)
    {
        var strokes = sheet.Paths.Select(p => (p.Points, p.Closed, Box: PlotDrawing.BoundsOf([p], []))).ToArray();
        return tiles.Where(t =>
        {
            var (lo, hi) = (t.Origin, t.Origin + new Vec2(t.WidthMm, t.HeightMm));
            bool Near((Vec2 Min, Vec2 Max) b) => b.Max.X >= lo.X && b.Min.X <= hi.X && b.Max.Y >= lo.Y && b.Min.Y <= hi.Y;
            return sheet.Texts.Any(x => Near(x.Box())) || strokes.Any(s =>
            {
                if (!Near(s.Box)) return false;
                var n = s.Points.Count;
                for (var i = 0; i < (s.Closed ? n : n - 1); i++)
                    if (Crosses(s.Points[i], s.Points[(i + 1) % n], lo, hi)) return true;
                return false;
            });
        }).ToArray();
    }

    /// <summary>¿El segmento pasa por el rectángulo?</summary>
    private static bool Crosses(Vec2 a, Vec2 b, Vec2 lo, Vec2 hi)
    {
        var (from, to) = (0.0, 1.0);
        foreach (var (start, delta, low, high) in new[] { (a.X, b.X - a.X, lo.X, hi.X), (a.Y, b.Y - a.Y, lo.Y, hi.Y) })
        {
            if (Math.Abs(delta) < 1e-12)
            {
                if (start < low || start > high) return false;
                continue;
            }
            var (t1, t2) = ((low - start) / delta, (high - start) / delta);
            (from, to) = (Math.Max(from, Math.Min(t1, t2)), Math.Min(to, Math.Max(t1, t2)));
            if (from > to) return false;
        }
        return true;
    }
}

/// <summary>Hoja de la impresora (mm), con lo que se guarda para pegar una con otra, para el rótulo de abajo y de aire alrededor del dibujo.</summary>
public readonly record struct PaperPage(double WidthMm, double HeightMm)
{
    public const double OverlapMm = 10;
    public const double FooterMm = 8;
    public const double AirMm = 5;
}

using System.Globalization;
using System.Text;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Output;

public enum DxfFlavor
{
    Aama,
    Astm,
}

/// <summary>Cómo exportar: AAMA o ASTM, solo la talla base o todas (nido escalado), y el nombre del modelo.</summary>
public sealed record DxfOptions(DxfFlavor Flavor, bool AllSizes, string StyleName);

/// <summary>Resultado de importar: el documento, una nota de lo que se ha importado y, de cada pieza, sus tallas y lo que haya que mirar.</summary>
public sealed record DxfImport(PatternDocument Document, string Note, IReadOnlyList<DxfPiece> Pieces);

/// <summary>Pieza importada (0.46): cuántas tallas traía el archivo y los avisos (vacío si todo ha casado).</summary>
public sealed record DxfPiece(int Id, string Name, int Sizes, IReadOnlyList<string> Warnings);

/// <summary>
/// DXF AAMA / ASTM (0.22), escrito a partir de las descripciones públicas del formato (no se ha probado contra
/// AccuMark). Una pieza por bloque, en mm («Units: METRIC»), con las capas: 1 corte y textos de la pieza, 2 puntos de
/// esquina, 3 puntos de curva, 4 piquetes, 6 lomo, 7 hilo, 8 líneas internas, 11 huecos, 13 taladros, 14 costura, 15 anotaciones;
/// en ASTM, además, 84/85/87 (copias de validación del contorno, internas y costura).
/// </summary>
public static partial class AamaDxf
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ── Exportar ─────────────────────────────────────────────────────────

    public static string Write(PatternDocument doc, DxfOptions options, DateTime when) => Write(doc, options, when, null);

    /// <summary>
    /// La talla base con un número de regla en cada punto, y su tabla de reglas aparte (0.46): la otra forma de llevar el escalado.
    /// Los dos archivos van juntos, con el mismo nombre (.dxf y .rul).
    /// </summary>
    public static (string Dxf, string Rules) WriteWithRules(PatternDocument doc, DxfOptions options, DateTime when)
    {
        if (doc.Sizes.StepCount == 0) throw new ArgumentException("Solo hay una talla: no hay escalado que llevar en una tabla de reglas.");
        var book = new RuleBook(doc);
        var dxf = Write(doc, options with { AllSizes = false }, when, book);
        return (dxf, new GradeRuleFile(Ascii(options.StyleName), [.. doc.Sizes.Names.Select(Ascii)], Ascii(doc.Sizes.BaseName), book.Totals).Write(when));
    }

    private static string Write(PatternDocument doc, DxfOptions options, DateTime when, RuleBook? book)
    {
        var w = new Writer();
        w.Pair(0, "SECTION");
        w.Pair(2, "HEADER");
        w.Pair(9, "$ACADVER");
        w.Pair(1, "AC1009");
        w.Pair(9, "$DWGCODEPAGE");
        w.Pair(3, "ANSI_1252");
        w.Pair(9, "$INSUNITS");
        w.Pair(70, "4");
        w.Pair(0, "ENDSEC");

        var layers = new[] { "1", "2", "3", "4", "6", "7", "8", "13", "14", "15" }.Concat(options.Flavor == DxfFlavor.Astm ? ["84", "85", "87"] : Array.Empty<string>()).ToArray();
        w.Pair(0, "SECTION");
        w.Pair(2, "TABLES");
        w.Pair(0, "TABLE");
        w.Pair(2, "LAYER");
        w.Pair(70, layers.Length.ToString(Inv));
        foreach (var l in layers)
        {
            w.Pair(0, "LAYER");
            w.Pair(2, l);
            w.Pair(70, "0");
            w.Pair(62, "7");
            w.Pair(6, "CONTINUOUS");
        }
        w.Pair(0, "ENDTAB");
        w.Pair(0, "ENDSEC");

        var sizes = options.AllSizes ? Enumerable.Range(0, doc.CutSizes.Count).ToArray() : [doc.Sizes.BaseIndex];
        var blocks = new List<string>();
        w.Pair(0, "SECTION");
        w.Pair(2, "BLOCKS");
        var used = new HashSet<string>();
        foreach (var piece in doc.PiecesOnTable)
            foreach (var k in sizes)
            {
                var name = BlockName(piece.Name, doc.CutSizes.Names[k], used);
                if (!WriteBlock(w, doc, piece, k, name, options, book)) continue;
                blocks.Add(name);
            }
        w.Pair(0, "ENDSEC");

        // Texto del modelo y los bloques puestos en su sitio (las coordenadas ya son las del patrón).
        w.Pair(0, "SECTION");
        w.Pair(2, "ENTITIES");
        var style = new List<string>
        {
            $"Style Name: {Ascii(options.StyleName)}",
            $"Creation Date: {when.ToString("dd-MM-yyyy", Inv)}",
            $"Creation Time: {when.ToString("HH:mm:ss", Inv)}",
            options.Flavor == DxfFlavor.Astm ? "Author: GEBECAD Professional;GEBECAD;" + Version : "Author: GEBECAD Professional",
            $"Sample Size: {Ascii(doc.Sizes.BaseName)}",
            $"Grade Rule Table: {(book is null ? "" : Ascii(options.StyleName))}",
            "Units: METRIC",
        };
        if (options.Flavor == DxfFlavor.Astm) style.Add("ASTM/D13 Proposal 1 Version: D6673-10");
        var y = 0.0;
        foreach (var line in style)
        {
            w.Text("1", new Vec2(0, y), 5, line);
            y -= 8;
        }
        foreach (var b in blocks)
        {
            w.Pair(0, "INSERT");
            w.Pair(8, "1");
            w.Pair(2, b);
            w.Point(new Vec2(0, 0));
        }
        w.Pair(0, "ENDSEC");
        w.Pair(0, "EOF");
        return w.ToString();
    }

    private static string Version => typeof(AamaDxf).Assembly.GetName().Version?.ToString(3) ?? "";

    /// <summary>Lo que se dibuja de una pieza en una talla. Los piquetes son también puntos del contorno.</summary>
    private sealed record Drawn(PatternDocument Doc, PieceEntity Piece, IReadOnlyList<Vec2> Cut, IReadOnlyList<Vec2> Notches, IReadOnlyList<Vec2>? Sew,
        IReadOnlyList<(IReadOnlyList<Vec2> Points, bool Fold)> Internals, IReadOnlyList<Hole> Holes);

    private static Drawn? Draw(PatternDocument doc, int pieceId, int sizeIndex)
    {
        var sized = doc.ForSize(sizeIndex).Whole;
        var piece = sized.FindPiece(pieceId)!;
        IReadOnlyList<Vec2> cut;
        try
        {
            cut = Polyline.Dedupe(sized.PieceCutLine(piece));
        }
        catch (ArgumentException)
        {
            return null;
        }
        if (cut.Count > 1 && cut[0].NearlyEquals(cut[^1], 1e-9)) cut = cut.Take(cut.Count - 1).ToArray();
        // Los piquetes son puntos del contorno: se meten como vértices del corte.
        var notches = new List<Vec2>();
        foreach (var n in piece.Notches)
        {
            try
            {
                notches.Add(sized.NotchGeometry(piece, n).Outer);
            }
            catch (ArgumentException)
            {
            }
        }
        notches.AddRange(sized.CornerNotches(piece).Select(n => n.Outer));
        cut = WithVertices(cut, notches);
        Vec2[]? sew = null;
        if (piece.SeamMm.Any(s => s > 0))
        {
            sew = Polyline.Dedupe(sized.PieceSewLine(piece)).ToArray();
            if (sew.Length > 1 && sew[0].NearlyEquals(sew[^1], 1e-9)) sew = sew[..^1];
        }
        var holes = sized.HolesOf(piece);
        return new Drawn(sized, piece, cut, notches, sew,
            [.. piece.Internals.Where(i => holes.All(h => !h.LineIds.Contains(i.LineId))).Select(i => (Line: sized.FindLine(i.LineId), i.Fold)).Where(i => i.Line is not null).Select(i => (sized.LinePolyline(i.Line!), i.Fold))], holes);
    }

    private static bool WriteBlock(Writer w, PatternDocument doc, PieceEntity basePiece, int sizeIndex, string blockName, DxfOptions options, RuleBook? book = null)
    {
        if (Draw(doc, basePiece.Id, sizeIndex) is not { } drawn) return false;
        var (sized, piece, cut, notches, _, _, _) = drawn;

        w.Pair(0, "BLOCK");
        w.Pair(8, "0");
        w.Pair(2, blockName);
        w.Pair(70, "0");
        w.Point(Vec2.Zero);
        w.Pair(3, blockName);

        w.Poly("1", cut, closed: true);
        if (options.Flavor == DxfFlavor.Astm) w.Poly("84", cut, closed: true);
        for (var i = 0; i < cut.Count; i++)
            w.Dot(IsTurn(cut, i) || notches.Any(n => n.NearlyEquals(cut[i], 1e-6)) ? "2" : "3", cut[i]);
        foreach (var n in notches) w.Dot("4", n);

        if (drawn.Sew is { } sew)
        {
            w.Poly("14", sew, closed: true);
            if (options.Flavor == DxfFlavor.Astm) w.Poly("87", sew, closed: true);
        }
        foreach (var (poly, fold) in drawn.Internals)
        {
            if (fold)
            {
                w.Line("6", poly[0], poly[^1]);
                continue;
            }
            w.Poly("8", poly, closed: false);
            if (options.Flavor == DxfFlavor.Astm) w.Poly("85", poly, closed: false);
        }
        // Huecos: lo que se corta, en su capa; su costura, con la de la pieza.
        foreach (var hole in drawn.Holes)
        {
            w.Poly("11", hole.Cut, closed: true);
            if (options.Flavor == DxfFlavor.Astm) w.Poly("86", hole.Cut, closed: true);
            if (!ReferenceEquals(hole.Cut, hole.Sew)) w.Poly("14", hole.Sew, closed: true);
        }
        w.Line("7", piece.GrainStart, piece.GrainEnd);
        foreach (var d in piece.Drills) w.Dot("13", d.Position);
        foreach (var a in piece.Annotations) w.Text("15", a.Position, Math.Max(a.HeightMm, 3), Ascii(doc.AnnotationText(piece, a)));
        // Los que siguen una línea: enteros, en su centro y con su giro.
        foreach (var t in LineTexts.Of(piece))
            if (LineTexts.Place(sized, piece, t, [1]) is [var middle]) w.Text("15", middle.At, Math.Max(t.HeightMm, 3), Ascii(doc.AnnotationText(piece, new Annotation(default, t.Text, t.HeightMm, 0))));
        book?.WriteNumbers(w, drawn);

        // Texto de la pieza.
        var cutInfo = doc.Model.CutOf(piece.Id);
        var qty = cutInfo?.Quantity ?? 1;
        var quantity = options.Flavor == DxfFlavor.Astm
            ? (cutInfo?.Pairs == true ? $"{qty / 2},{qty / 2}" : $"{qty},0")
            : qty.ToString(Inv);
        var at = Polygon.Centroid(cut);
        var texts = new List<string> { $"Piece Name: {Ascii(piece.Name)}", $"Size: {Ascii(doc.CutSizes.Names[sizeIndex])}", $"Quantity: {quantity}" };
        if (cutInfo is not null) texts.Add($"Category: {Ascii(cutInfo.Fabric)}");
        foreach (var t in texts)
        {
            w.Text("1", at, 5, t);
            at -= new Vec2(0, 8);
        }
        w.Pair(0, "ENDBLK");
        w.Pair(8, "0");
        return true;
    }

    /// <summary>Esquina (punto de giro): el contorno cambia de dirección más de 15° en ese vértice.</summary>
    private static bool IsTurn(IReadOnlyList<Vec2> poly, int i)
    {
        var n = poly.Count;
        var a = (poly[i] - poly[(i - 1 + n) % n]).Normalized();
        var b = (poly[(i + 1) % n] - poly[i]).Normalized();
        return Math.Acos(Math.Clamp(a.X * b.X + a.Y * b.Y, -1, 1)) > 15 * Math.PI / 180;
    }

    /// <summary>El polígono cerrado con esos puntos (que están sobre él) metidos como vértices.</summary>
    private static IReadOnlyList<Vec2> WithVertices(IReadOnlyList<Vec2> poly, IReadOnlyList<Vec2> extra)
    {
        var list = poly.ToList();
        foreach (var p in extra)
        {
            if (list.Any(v => v.NearlyEquals(p, 1e-6))) continue;
            var (best, bestD) = (-1, double.MaxValue);
            for (var i = 0; i < list.Count; i++)
            {
                var d = Polyline.Closest([list[i], list[(i + 1) % list.Count]], p).Distance;
                if (d < bestD) (best, bestD) = (i, d);
            }
            if (best >= 0 && bestD < 0.5) list.Insert(best + 1, p);
        }
        return list;
    }

    private static string BlockName(string piece, string size, HashSet<string> used)
    {
        var clean = new string(Ascii(piece).Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
        var name = $"{(clean.Length == 0 ? "PIEZA" : clean)}_{new string(Ascii(size).Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray())}";
        var unique = name;
        for (var i = 2; !used.Add(unique); i++) unique = $"{name}_{i}";
        return unique;
    }

    /// <summary>Texto que entiende un DXF R12 (página 1252): se quitan los saltos de línea y lo que no es latino.</summary>
    private static string Ascii(string s) => new(s.Select(c => c is '\r' or '\n' ? ' ' : c > 255 ? '?' : c).ToArray());

    /// <summary>Reglas del modelo: mira cuánto se mueve cada punto en cada talla y da un número a cada movimiento distinto.</summary>
    private sealed class RuleBook(PatternDocument doc)
    {
        /// <summary>Lo que puede separarse un punto sin regla del sitio que le toca al repartir entre los que la tienen (mm).</summary>
        private const double ToleranceMm = 0.3;

        private readonly Dictionary<string, int> numbers = [];

        public Dictionary<int, Vec2[]> Totals { get; } = [];

        private int NumberOf(IReadOnlyList<Vec2> totals)
        {
            Vec2[] rounded = [.. totals.Select(t => new Vec2(Math.Round(t.X, 3) + 0.0, Math.Round(t.Y, 3) + 0.0))];
            var key = string.Join(";", rounded.Select(t => $"{t.X.ToString(Inv)},{t.Y.ToString(Inv)}"));
            if (numbers.TryGetValue(key, out var number)) return number;
            numbers[key] = number = numbers.Count + 1;
            Totals[number] = rounded;
            return number;
        }

        public void WriteNumbers(Writer w, Drawn main)
        {
            var sizes = Enumerable.Range(0, doc.Sizes.Count).Select(k => k == doc.Sizes.BaseIndex ? main : Draw(doc, main.Piece.Id, k)).ToArray();
            void Text(string layer, Vec2 at, IReadOnlyList<Vec2> places) => w.Text(layer, at, 5, $"# {NumberOf([.. places.Select(p => p - at)]).ToString(Inv)}");
            void Line(string layer, IReadOnlyList<Vec2> points, bool closed, Func<Drawn, IReadOnlyList<Vec2>?> of, IReadOnlyList<Vec2> also)
            {
                var places = sizes.Select(s => s is null || of(s) is not { Count: > 1 } other ? points
                    : closed ? NestMatch.Closed(RingOf(points), RingOf(other)) : NestMatch.Open(points, other)).ToArray();
                foreach (var i in Ruled(points, places, closed, also)) Text(layer, points[i], [.. places.Select(p => p[i])]);
            }

            Line("1", main.Cut, true, s => s.Cut, main.Notches);
            if (main.Sew is { } sew) Line("14", sew, true, s => s.Sew, []);
            var inner = -1;
            for (var i = 0; i < main.Internals.Count; i++)
            {
                inner = i;
                if (!main.Internals[i].Fold) Line("8", main.Internals[i].Points, false, s => s.Internals.Count == main.Internals.Count ? s.Internals[inner].Points : null, []);
            }
            for (var i = 0; i < main.Holes.Count; i++)
            {
                var hole = i;
                Hole? In(Drawn s) => s.Holes.Count == main.Holes.Count ? s.Holes[hole] : null;
                Line("11", main.Holes[i].Cut, true, s => In(s)?.Cut, []);
                if (!ReferenceEquals(main.Holes[i].Cut, main.Holes[i].Sew)) Line("14", main.Holes[i].Sew, true, s => In(s)?.Sew, []);
            }
            for (var i = 0; i < main.Notches.Count; i++)
                if (sizes.All(s => s is not null && s.Notches.Count == main.Notches.Count)) Text("4", main.Notches[i], [.. sizes.Select(s => s!.Notches[i])]);
            for (var i = 0; i < main.Piece.Drills.Count; i++) Text("13", main.Piece.Drills[i].Position, [.. sizes.Select(s => (s ?? main).Piece.Drills[i].Position)]);
        }

        private static Ring RingOf(IReadOnlyList<Vec2> points) => new(points, NestMatch.CornersOf(points, 12));

        /// <summary>Puntos que llevan número: las esquinas, los piquetes y los justos para que lo demás salga bien repartiendo entre ellos.</summary>
        private static SortedSet<int> Ruled(IReadOnlyList<Vec2> points, IReadOnlyList<IReadOnlyList<Vec2>> places, bool closed, IReadOnlyList<Vec2> also)
        {
            var n = points.Count;
            var chosen = new SortedSet<int>(Enumerable.Range(0, n).Where(i => closed ? IsTurn(points, i) : i == 0 || i == n - 1 || IsTurn(points, i)));
            foreach (var p in also) chosen.Add(Enumerable.Range(0, n).MinBy(i => points[i].DistanceTo(p)));
            if (chosen.Count == 0) chosen.Add(0);
            if (closed && chosen.Count == 1) chosen.Add((chosen.Min + (n / 2)) % n);
            var pending = new Queue<(int From, int To)>();
            var first = chosen.ToArray();
            for (var i = 0; i + 1 < first.Length; i++) pending.Enqueue((first[i], first[i + 1]));
            if (closed) pending.Enqueue((first[^1], first[0] + n));
            while (pending.Count > 0)
            {
                var (from, to) = pending.Dequeue();
                if (to - from < 2) continue;
                var walked = new double[to - from + 1];
                for (var i = 1; i < walked.Length; i++) walked[i] = walked[i - 1] + points[(from + i - 1) % n].DistanceTo(points[(from + i) % n]);
                var (worst, distance) = (-1, ToleranceMm);
                foreach (var p in places)
                {
                    Vec2 Shift(int i) => p[i % n] - points[i % n];
                    for (var i = 1; i < walked.Length - 1; i++)
                    {
                        var t = walked[^1] < 1e-9 ? 0 : walked[i] / walked[^1];
                        var d = (Shift(from) * (1 - t) + Shift(to) * t).DistanceTo(Shift(from + i));
                        if (d > distance) (worst, distance) = (from + i, d);
                    }
                }
                if (worst < 0) continue;
                chosen.Add(worst % n);
                pending.Enqueue((from, worst));
                pending.Enqueue((worst, to));
            }
            return chosen;
        }
    }

    private sealed class Writer
    {
        private readonly StringBuilder sb = new();

        public void Pair(int code, string value) => sb.Append(code.ToString(Inv).PadLeft(3)).Append('\n').Append(value).Append('\n');

        private static string N(double v) => Math.Round(v, 4).ToString("0.####", Inv);

        public void Point(Vec2 p)
        {
            Pair(10, N(p.X));
            Pair(20, N(p.Y));
            Pair(30, "0");
        }

        public void Dot(string layer, Vec2 p)
        {
            Pair(0, "POINT");
            Pair(8, layer);
            Point(p);
        }

        public void Line(string layer, Vec2 a, Vec2 b)
        {
            Pair(0, "LINE");
            Pair(8, layer);
            Point(a);
            Pair(11, N(b.X));
            Pair(21, N(b.Y));
            Pair(31, "0");
        }

        public void Poly(string layer, IReadOnlyList<Vec2> pts, bool closed)
        {
            Pair(0, "POLYLINE");
            Pair(8, layer);
            Pair(66, "1");
            Point(Vec2.Zero);
            Pair(70, closed ? "1" : "0");
            foreach (var p in pts)
            {
                Pair(0, "VERTEX");
                Pair(8, layer);
                Point(p);
            }
            Pair(0, "SEQEND");
            Pair(8, layer);
        }

        public void Text(string layer, Vec2 at, double height, string text)
        {
            Pair(0, "TEXT");
            Pair(8, layer);
            Point(at);
            Pair(40, N(height));
            Pair(1, text);
        }

        public override string ToString() => sb.ToString();
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Output;

/// <summary>
/// Importar DXF (0.46: con todas sus tallas). Las tallas vienen de una de estas dos maneras: un bloque por talla, o solo la talla
/// base con un número de regla en cada punto y su tabla de reglas aparte (.rul). De las dos sale una pieza con sus puntos escalados.
/// </summary>
public static partial class AamaDxf
{
    /// <summary>Cuánto puede separarse una curva importada de la del archivo (mm): menos que el grueso de una raya de lápiz.</summary>
    private const double CurveToleranceMm = 0.3;

    /// <summary>
    /// Lee un DXF AAMA/ASTM con todas sus tallas: contorno, costura, piquetes, hilo, taladros, líneas de dentro, textos y nombre.
    /// <paramref name="rulesText"/>: la tabla de reglas (.rul) que lo acompaña, si la hay.
    /// </summary>
    public static DxfImport Read(string text, string? rulesText = null)
    {
        var (blocks, entities) = Parse(text);
        var rules = string.IsNullOrWhiteSpace(rulesText) ? null : GradeRuleFile.Read(rulesText);
        var style = new Block { Entities = entities };
        var factor = (style.Info("Units") ?? "METRIC").StartsWith("ENGLISH", StringComparison.OrdinalIgnoreCase) ? 25.4 : 1;

        // Bloques con un contorno en la capa 1, cada uno con su INSERT; o las piezas sueltas, si no hay bloques.
        var found = new List<SizedBlock>();
        var lastName = (string?)null;
        foreach (var b in blocks.Values.Where(b => b.Entities.Any(e => e.Layer == "1" && e.IsRing)))
        {
            var ins = entities.FirstOrDefault(x => x.Type == "INSERT" && string.Equals(x.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            var angle = (ins?.Rotation ?? 0) * Math.PI / 180;
            var (c, s) = (Math.Cos(angle) * factor, Math.Sin(angle) * factor);
            var scale = ins?.Scale ?? new Vec2(1, 1);
            var size = b.Info("Size") ?? b.Info("Size Name");
            // En algunos archivos solo la talla base lleva el nombre de la pieza: las que van detrás son de la misma.
            var name = b.Info("Piece Name") ?? (size is not null ? lastName : null) ?? b.Name;
            lastName = name;
            found.Add(new SizedBlock(b, name, string.IsNullOrWhiteSpace(size) ? null : size.Trim(), new Affine2(c * scale.X, -s * scale.Y, s * scale.X, c * scale.Y, Vec2.Zero),
                (ins?.Points.FirstOrDefault() ?? Vec2.Zero) * factor));
        }
        if (found.Count == 0)
            foreach (var e in entities.Where(e => e.Layer == "1" && e.IsRing))
                found.Add(new SizedBlock(new Block { Name = "Pieza", Entities = [e] }, "Pieza", null, new Affine2(factor, 0, 0, factor, Vec2.Zero), Vec2.Zero));
        if (found.Count == 0) throw new ArgumentException("El archivo no tiene piezas: no hay ningún contorno cerrado en la capa 1.");

        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        SetSizes(stack, [.. found.Select(f => f.Size).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)], rules, style.Info("Sample Size"));

        var several = found.Select(f => f.Size).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;
        var (pieces, unread) = (new List<Source>(), new List<string>());
        foreach (var blocksOf in Grouped(found))
        {
            if (Source.From(blocksOf, doc.Sizes, several) is { } source) pieces.Add(source);
            else unread.Add(blocksOf[0].Name);
        }
        Spread(pieces);

        var made = new List<DxfPiece>();
        var used = new Dictionary<int, List<int>>();
        foreach (var source in pieces)
        {
            var before = stack.Depth;
            try
            {
                made.Add(new Builder(stack, source, rules).Build(used));
            }
            catch (ArgumentException)
            {
                while (stack.Depth > before) stack.Undo();
                unread.Add(source.Name);
            }
        }
        if (made.Count == 0) throw new ArgumentException("No se ha podido leer ninguna pieza del archivo.");
        if (rules is not null) Library(stack, rules, used);

        var numbered = pieces.Any(p => p.HasRules);
        var graded = made.Count(p => p.Sizes > 1) > 0 || (rules is not null && numbered);
        var note = $"Importadas {made.Count} pieza{(made.Count == 1 ? "" : "s")}"
            + (graded ? $" con {doc.Sizes.Count} tallas (de la {doc.Sizes.Names[0]} a la {doc.Sizes.Names[^1]}, base {doc.Sizes.BaseName})" : doc.Sizes.Count > 0 ? $" en la talla base ({doc.Sizes.BaseName})" : "") + ".";
        if (!graded && numbered) note += " Los puntos llevan número de regla, pero falta la tabla de reglas: pon el archivo .rul en la misma carpeta y con el mismo nombre, y vuelve a importar.";
        if (unread.Count > 0) note += $" No se han podido leer: {string.Join(", ", unread)}.";
        return new DxfImport(doc, note, made);
    }

    /// <summary>Bloque de una pieza en una talla: <paramref name="Linear"/> pasa a mm y gira; <paramref name="Offset"/> es dónde va puesto.</summary>
    private sealed record SizedBlock(Block Block, string Name, string? Size, Affine2 Linear, Vec2 Offset);

    /// <summary>La tabla de tallas del archivo: el orden de la tabla de reglas si la hay; si no, de menor a mayor.</summary>
    private static void SetSizes(UndoStack stack, IReadOnlyList<string> names, GradeRuleFile? rules, string? sample)
    {
        var sizes = rules is not null && names.All(n => rules.Sizes.Contains(n, StringComparer.OrdinalIgnoreCase)) ? rules.Sizes : SizeTable.Sorted(names);
        if (sizes.Count == 0) return;
        int At(string? name) => name is null ? -1 : sizes.ToList().FindIndex(s => string.Equals(s, name.Trim(), StringComparison.OrdinalIgnoreCase));
        var baseIndex = At(sample) is >= 0 and var i ? i : At(rules?.Sample) is >= 0 and var j ? j : sizes.Count / 2;
        if (SizeTable.Validate(sizes, baseIndex) is null) stack.Execute(new SetSizeTableCommand(sizes, baseIndex));
    }

    /// <summary>Los bloques de cada pieza. Si hay varias con el mismo nombre, la primera de cada talla va con las primeras, la segunda con las segundas…</summary>
    private static IEnumerable<List<SizedBlock>> Grouped(IReadOnlyList<SizedBlock> found)
    {
        foreach (var g in found.GroupBy(f => f.Name))
        {
            var chains = new List<List<SizedBlock>>();
            foreach (var b in g)
            {
                var chain = b.Size is null ? null : chains.FirstOrDefault(c => c.All(x => x.Size is not null && !string.Equals(x.Size, b.Size, StringComparison.OrdinalIgnoreCase)));
                if (chain is null) chains.Add([b]);
                else chain.Add(b);
            }
            foreach (var c in chains) yield return c;
        }
    }

    /// <summary>Lo que hay dibujado de una pieza en una talla, en mm.</summary>
    private sealed record Shape(IReadOnlyList<Vec2> Cut, IReadOnlyList<Vec2>? Sew, IReadOnlyList<Vec2> Turns, IReadOnlyList<(string Layer, IReadOnlyList<Vec2> Points)> Inner,
        IReadOnlyList<(Vec2 At, string Layer, bool Wide)> Notches, IReadOnlyList<Vec2> Drills, IReadOnlyList<(string Layer, Vec2 At, int Number)> Rules)
    {
        public static Shape? From(Block b, Affine2 map)
        {
            static Entity? Biggest(Block b, string layer) => b.Entities.Where(e => e.Layer == layer && e.IsRing).MaxBy(e => Math.Abs(Polygon.SignedArea(e.Points)));
            IReadOnlyList<Vec2>? Ring(string layer) =>
                Biggest(b, layer) is { } e && Clean(e.Points.Select(map.Apply)) is { Count: >= 3 } pts && Math.Abs(Polygon.SignedArea(pts)) >= 1 ? pts : null;
            Vec2[] Dots(params string[] layers) => [.. b.Entities.Where(e => layers.Contains(e.Layer) && e.Type == "POINT" && e.Points.Count > 0).Select(e => map.Apply(e.Points[0]))];
            if (Ring("1") is not { } cut) return null;
            // La costura de un hueco (0.54) va en la capa 14 como la de la pieza: es la vuelta que rodea su corte siempre a la misma distancia.
            Entity[] RingsOf(string layer) => [.. b.Entities.Where(e => e.Layer == layer && e.IsRing)];
            IReadOnlyList<Vec2> Whole(Entity e) => Clean((e.Points[0].NearlyEquals(e.Points[^1], 1e-6) ? e.Points : e.Points.Append(e.Points[0])).Select(map.Apply), closed: false);
            var seamsOfHoles = new HashSet<Entity>(ReferenceEqualityComparer.Instance);
            var holes = new Dictionary<Entity, Entity>(ReferenceEqualityComparer.Instance);
            foreach (var hole in RingsOf("11"))
            {
                var own = Whole(hole);
                double[] Gaps(IReadOnlyList<Vec2> other) => [.. Enumerable.Range(0, own.Count - 1).Select(i => Polyline.Closest(other, (own[i] + own[i + 1]) * 0.5).Distance)];
                foreach (var ring in RingsOf("14").OrderBy(e => Math.Abs(Polygon.SignedArea(e.Points))))
                {
                    var sewn = Whole(ring);
                    if (seamsOfHoles.Contains(ring) || sewn.Count < 4 || !own.All(p => Polygon.Contains(sewn, p)) || Gaps(sewn) is not { Length: > 0 } gaps || gaps.Max() - gaps.Min() > 0.5) continue;
                    if (sewn.Average(p => Polyline.Closest([.. cut, cut[0]], p).Distance) < gaps.Average()) continue;
                    seamsOfHoles.Add(ring);
                    holes[hole] = ring;
                    break;
                }
            }
            IReadOnlyList<Vec2>? sewRing = RingsOf("14").Where(e => !seamsOfHoles.Contains(e)).MaxBy(e => Math.Abs(Polygon.SignedArea(e.Points))) is { } outer
                && Clean(outer.Points.Select(map.Apply)) is { Count: >= 3 } outline && Math.Abs(Polygon.SignedArea(outline)) >= 1 ? outline : null;
            var inner = b.Entities.Where(e => (e.Layer is "8" or "11" or "6") && e.Points.Count >= 2 && (e.Type is "LINE" or "POLYLINE" or "LWPOLYLINE"))
                .Select(e => holes.TryGetValue(e, out var sewn) ? ("14", Points: Whole(sewn)) : (e.Layer, Points: (IReadOnlyList<Vec2>)Clean((e.Closed && !e.Points[0].NearlyEquals(e.Points[^1], 1e-6) ? e.Points.Append(e.Points[0]) : e.Points).Select(map.Apply), closed: false)))
                .Where(e => e.Points.Count >= 2).ToArray();
            return new Shape(cut, sewRing, Dots("2"), inner,
                [.. b.Entities.Where(e => e.Type == "POINT" && (e.Layer is "4" or "80" or "81" or "82" or "83") && e.Points.Count > 0).Select(e => (map.Apply(e.Points[0]), e.Layer, e.Width > 0))],
                Dots("13"),
                [.. b.Entities.Where(e => (e.Type is "TEXT" or "MTEXT") && e.Points.Count > 0).Select(e => (e, M: RuleText().Match(e.Text))).Where(x => x.M.Success && x.M.Groups[1].Value.Length < 9)
                    .Select(x => (x.e.Layer, map.Apply(x.e.Points[0]), int.Parse(x.M.Groups[1].Value, Inv)))]);
        }

        public Shape Moved(Vec2 by) => new([.. Cut.Select(p => p + by)], Sew?.Select(p => p + by).ToArray(), [.. Turns.Select(p => p + by)], [.. Inner.Select(i => (i.Layer, (IReadOnlyList<Vec2>)[.. i.Points.Select(p => p + by)]))],
            [.. Notches.Select(n => (n.At + by, n.Layer, n.Wide))], [.. Drills.Select(p => p + by)], [.. Rules.Select(r => (r.Layer, r.At + by, r.Number))]);

        public (Vec2 Min, Vec2 Max) Box => (new Vec2(Cut.Min(p => p.X), Cut.Min(p => p.Y)), new Vec2(Cut.Max(p => p.X), Cut.Max(p => p.Y)));

        public Vec2 Middle => (Box.Min + Box.Max) * 0.5;
    }

    /// <summary>«# 12» o «# 12, 3» junto a un punto: su número de regla.</summary>
    [GeneratedRegex(@"^\s*#\s*(\d+)")]
    private static partial Regex RuleText();

    /// <summary>Una pieza del archivo con lo que trae en cada talla (null donde no viene), ya apiladas sobre la talla de referencia.</summary>
    private sealed class Source(string name, Block block, Affine2 map, Shape?[] shapes, int reference, bool several)
    {
        /// <summary>El archivo trae varias tallas (aunque esta pieza solo venga en una).</summary>
        public bool Several { get; } = several;

        public string Name { get; } = name;

        /// <summary>El bloque de la talla de referencia: la base, o la más cercana si la base no viene.</summary>
        public Block Block { get; } = block;

        public Affine2 Map { get; private set; } = map;

        public Shape?[] Shapes { get; } = shapes;

        public int Reference { get; } = reference;

        public Shape Main => Shapes[Reference]!;

        public bool HasRules => Main.Rules.Count > 0;

        public void Move(Vec2 by)
        {
            for (var k = 0; k < Shapes.Length; k++) Shapes[k] = Shapes[k]?.Moved(by);
            Map = Map with { T = Map.T + by };
        }

        public static Source? From(IReadOnlyList<SizedBlock> blocks, SizeTable sizes, bool several)
        {
            int At(SizedBlock b) => b.Size is null ? sizes.BaseIndex : Math.Max(0, sizes.Names.ToList().FindIndex(n => string.Equals(n, b.Size, StringComparison.OrdinalIgnoreCase)));
            var shapes = new Shape?[sizes.Count];
            var from = new SizedBlock?[sizes.Count];
            foreach (var b in blocks)
            {
                var k = At(b);
                if (from[k] is not null || Shape.From(b.Block, b.Linear) is not { } shape) continue;
                (from[k], shapes[k]) = (b, shape);
            }
            if (shapes.All(s => s is null)) return null;
            var main = Enumerable.Range(0, shapes.Length).Where(k => shapes[k] is not null).MinBy(k => Math.Abs(k - sizes.BaseIndex));
            var origin = from[main]!.Offset;
            var center = shapes[main]!.Middle + origin;
            var reach = shapes[main]!.Box.Max.DistanceTo(shapes[main]!.Box.Min) * 0.5;
            for (var k = 0; k < shapes.Length; k++)
                if (shapes[k] is { } s)
                {
                    // Las tallas de una pieza comparten origen. Si el archivo las trae repartidas por el dibujo, se apilan por el centro.
                    var by = new[] { origin, from[k]!.Offset }.MinBy(o => (s.Middle + o).DistanceTo(center) > reach ? 1 : 0);
                    shapes[k] = s.Moved((s.Middle + by).DistanceTo(center) > reach ? center - s.Middle : by);
                }
            var name = blocks[0].Name.Trim();
            if (PieceEntity.ValidateName(name) is not null) name = name.Length == 0 ? "Pieza" : name[..Math.Min(name.Length, PieceEntity.MaxNameLength)].Trim();
            return new Source(name, from[main]!.Block, from[main]!.Linear with { T = origin }, shapes, main, several);
        }
    }

    /// <summary>Si el archivo trae las piezas amontonadas (todas en el origen), se reparten en filas.</summary>
    private static void Spread(IReadOnlyList<Source> pieces)
    {
        static double Area((Vec2 Min, Vec2 Max) b) => Math.Max(0, b.Max.X - b.Min.X) * Math.Max(0, b.Max.Y - b.Min.Y);
        static double Shared((Vec2 Min, Vec2 Max) a, (Vec2 Min, Vec2 Max) b) =>
            Area((new Vec2(Math.Max(a.Min.X, b.Min.X), Math.Max(a.Min.Y, b.Min.Y)), new Vec2(Math.Min(a.Max.X, b.Max.X), Math.Min(a.Max.Y, b.Max.Y))));
        var boxes = pieces.Select(p => p.Main.Box).ToArray();
        var piled = Enumerable.Range(0, boxes.Length).Any(i => Enumerable.Range(0, i).Any(j => Shared(boxes[i], boxes[j]) > 0.3 * Math.Min(Area(boxes[i]), Area(boxes[j]))));
        if (!piled) return;
        const double gap = 50;
        var width = Math.Max(2000, boxes.Max(b => b.Max.X - b.Min.X));
        var (x, top, tall) = (0.0, 0.0, 0.0);
        for (var i = 0; i < boxes.Length; i++)
        {
            var (w, h) = (boxes[i].Max.X - boxes[i].Min.X, boxes[i].Max.Y - boxes[i].Min.Y);
            if (x > 0 && x + w > width) (x, top, tall) = (0, top - tall - gap, 0);
            pieces[i].Move(new Vec2(x - boxes[i].Min.X, top - boxes[i].Max.Y));
            x += w + gap;
            tall = Math.Max(tall, h);
        }
    }

    /// <summary>Las reglas que usa el archivo pasan a la biblioteca con su número, y los puntos quedan enlazados a la suya.</summary>
    private static void Library(UndoStack stack, GradeRuleFile rules, IReadOnlyDictionary<int, List<int>> used)
    {
        var doc = stack.Document;
        foreach (var (number, points) in used.OrderBy(u => u.Key))
        {
            if (number is < 1 or > GradeRule.MaxNumber || StepsOf(rules, number, doc.Sizes) is not { } steps) continue;
            stack.Execute(new SaveGradeRuleCommand(new GradeRule(number, "", steps)));
            var same = points.Where(id => doc.FindPoint(id)?.Grade is { } g && g.Zip(steps).All(p => p.First.NearlyEquals(p.Second, 1e-3))).ToArray();
            if (same.Length > 0) stack.Execute(new AssignGradeRuleCommand(same, number));
        }
    }

    private static Vec2[]? StepsOf(GradeRuleFile rules, int number, SizeTable sizes) =>
        rules.Totals.TryGetValue(number, out var totals) && totals.Length == sizes.Count ? Steps(totals, sizes) : null;

    private static Vec2[] Steps(IReadOnlyList<Vec2> totals, SizeTable sizes)
    {
        var from = totals[sizes.BaseIndex];
        return [.. Grading.FromTotals([.. totals.Select(t => t - from)], sizes).Select(s => new Vec2(Math.Round(s.X, 6) + 0.0, Math.Round(s.Y, 6) + 0.0))];
    }

    /// <summary>Convierte una pieza del archivo en una pieza escalada del patrón.</summary>
    private sealed class Builder(UndoStack stack, Source source, GradeRuleFile? rules)
    {
        private readonly PatternDocument doc = stack.Document;
        private readonly List<string> warnings = [];
        private readonly int sizes = stack.Document.Sizes.Count;
        private readonly bool nest = source.Shapes.Count(s => s is not null) > 1;

        private bool ByRules => !nest && rules is not null && source.HasRules;

        public DxfPiece Build(Dictionary<int, List<int>> used)
        {
            var main = source.Main;
            var sew = main.Sew is not null;
            var ring = (sew ? main.Sew! : main.Cut).ToList();
            var forced = new Dictionary<int, int>(); // punto del contorno → número de su regla
            if (ByRules) Insert(ring, sew);
            var corners = Corners(ring, main, sew);
            var places = ByRules ? RulePlaces(ring, corners, sew, forced) : NestPlaces(ring, corners, sew);
            Missing();

            // Contorno: una línea por cada dos esquinas, con los puntos justos para que la curva sea la misma en todas las tallas.
            var outline = new GradedLines(places, doc.Sizes, CurveToleranceMm);
            for (var c = 0; c < corners.Count; c++)
            {
                var (from, to) = (corners[c], corners[(c + 1) % corners.Count]);
                var run = new List<int> { from };
                for (var j = (from + 1) % ring.Count; j != to; j = (j + 1) % ring.Count) run.Add(j);
                run.Add(to);
                outline.Add(run, [0, .. Enumerable.Range(1, run.Count - 2).Where(i => forced.ContainsKey(run[i])), run.Count - 1], []);
            }
            var geometry = outline.Create("Importar DXF");
            stack.Execute(geometry);
            foreach (var (vertex, number) in forced)
                if (outline.IndexOf(vertex) is { } at)
                {
                    if (!used.TryGetValue(number, out var list)) used[number] = list = [];
                    list.Add(geometry.CreatedPointIds[at]);
                }

            var internals = Internals();
            var create = new CreatePieceCommand(geometry.CreatedLineIds, source.Name, 0);
            stack.Execute(create);
            var id = create.CreatedId;
            stack.Execute(new ApplyEditCommand("Importar DXF", d =>
            {
                var batch = new EditBatch();
                foreach (var (line, _) in holeLines) batch.ReplacedLines.Add(d.LineOf(line).WithLabel(LineLabels.Hole));
                batch.ReplacedPieces.Add(Finished(d, d.PieceOf(id), sew, internals));
                return batch;
            }));
            GradeNotches(id);
            Check(id, sew);
            var count = ByRules ? sizes : source.Shapes.Count(s => s is not null);
            return new DxfPiece(id, source.Name, count, warnings);
        }

        // ── Esquinas ─────────────────────────────────────────────────────

        /// <summary>Las de la capa 2 que están en el contorno (los piquetes también llevan ese punto, y no son esquinas); si no hay, donde gira.</summary>
        private static List<int> Corners(IReadOnlyList<Vec2> ring, Shape main, bool sew)
        {
            var list = new List<int>();
            for (var i = 0; i < ring.Count; i++)
            {
                var turn = Math.Abs(NestMatch.TurnAt(ring, i));
                var marked = main.Turns.Any(t => t.DistanceTo(ring[i]) < 0.05) && (turn > 8 || main.Notches.All(n => n.At.DistanceTo(ring[i]) > 0.05));
                // En la costura, la esquina suave (menos de 30°) se reconoce porque el corte tiene su esquina marcada enfrente.
                if (sew && !marked && turn is > 8 and <= 30)
                {
                    var gap = Polyline.Closest([.. main.Cut, main.Cut[0]], ring[i]).Distance;
                    marked = main.Turns.Any(t => t.DistanceTo(ring[i]) <= gap * 1.2 + 0.1 && main.Notches.All(n => n.At.DistanceTo(t) > 0.05));
                }
                marked = marked || NestMatch.StraightMeetsCurve(ring, i);
                if (marked || (turn > 30 && (sew || main.Turns.Count == 0)) || turn > 60) list.Add(i);
            }
            if (list.Count < 2) list = [.. NestMatch.CornersOf(ring, 30)];
            if (list.Count == 1) list.Add((list[0] + (ring.Count / 2)) % ring.Count);
            if (list.Count == 0) list = [0, ring.Count / 2];
            list.Sort();
            return list;
        }

        private static Ring RingOf(IReadOnlyList<Vec2> ring, IReadOnlyList<int> corners) => new(ring, [.. NestMatch.CornersOf(ring, 12).Union(corners).Order()]);

        // ── Dónde está cada punto en cada talla ──────────────────────────

        /// <summary>Con un bloque por talla: se casa cada contorno con el de referencia.</summary>
        private Vec2[][] NestPlaces(IReadOnlyList<Vec2> ring, IReadOnlyList<int> corners, bool sew)
        {
            var known = new Vec2[]?[sizes];
            for (var k = 0; k < sizes; k++)
            {
                if (source.Shapes[k] is not { } shape) continue;
                if (k == source.Reference) known[k] = [.. ring];
                else if (!sew || shape.Sew is not null)
                {
                    var other = sew ? shape.Sew! : shape.Cut;
                    known[k] = NestMatch.Closed(RingOf(ring, corners), RingOf(other, []));
                }
                else
                {
                    var cut = source.Main.Cut;
                    known[k] = Carried(cut, NestMatch.Closed(RingOf(cut, []), RingOf(shape.Cut, [])), ring, corners);
                }
            }
            return NestMatch.Fill(known);
        }

        /// <summary>La costura se mueve con el corte que tiene al lado: cada esquina con la suya, y lo demás con el punto más cercano.</summary>
        private static Vec2[] Carried(IReadOnlyList<Vec2> cut, IReadOnlyList<Vec2> moved, IReadOnlyList<Vec2> ring, IReadOnlyList<int> corners)
        {
            var turns = NestMatch.CornersOf(cut, 15);
            var result = new Vec2[ring.Count];
            for (var i = 0; i < ring.Count; i++)
            {
                var (edge, t, near) = (0, 0.0, double.MaxValue);
                for (var j = 0; j < cut.Count; j++)
                {
                    var (a, b) = (cut[j], cut[(j + 1) % cut.Count]);
                    var hit = Polyline.Closest([a, b], ring[i]);
                    if (hit.Distance < near) (edge, t, near) = (j, a.DistanceTo(b) < 1e-9 ? 0 : hit.Along / a.DistanceTo(b), hit.Distance);
                }
                if (corners.Contains(i) && turns.Length > 0 && turns.MinBy(c => cut[c].DistanceTo(ring[i])) is var corner && cut[corner].DistanceTo(ring[i]) <= near * 4 + 0.5)
                    (edge, t) = (corner, 0);
                var shift = (moved[edge] - cut[edge]) * (1 - t) + (moved[(edge + 1) % cut.Count] - cut[(edge + 1) % cut.Count]) * t;
                result[i] = ring[i] + shift;
            }
            return result;
        }

        // ── Con números de regla ─────────────────────────────────────────

        /// <summary>Los puntos con número que caen en medio de un tramo pasan a ser puntos del contorno.</summary>
        private void Insert(List<Vec2> ring, bool sew)
        {
            foreach (var r in source.Main.Rules.Where(r => r.Layer == (sew ? "14" : "1")))
            {
                if (ring.Any(p => p.DistanceTo(r.At) < 0.05)) continue;
                var at = Enumerable.Range(0, ring.Count).MinBy(i => Polyline.Closest([ring[i], ring[(i + 1) % ring.Count]], r.At).Distance);
                if (Polyline.Closest([ring[at], ring[(at + 1) % ring.Count]], r.At).Distance < 0.5) ring.Insert(at + 1, r.At);
            }
        }

        /// <summary>Lo que se mueve en cada talla un punto con esa regla, girado según la línea de referencia de la pieza (capa 5); null si no está en la tabla.</summary>
        private Vec2[]? TotalsOf(int number)
        {
            if (rules is null || !rules.Totals.TryGetValue(number, out var totals) || totals.Length != sizes) return null;
            if (source.Block.Entities.FirstOrDefault(e => e.Layer == "5" && e.Points.Count >= 2) is not { } line) return totals;
            var d = source.Map.Linear(line.Points[^1] - line.Points[0]);
            if (d.Length < 1e-6 || Math.Abs(d.Y) < 1e-6 * Math.Abs(d.X) && d.X > 0) return totals;
            var turn = Affine2.Rotation(Vec2.Zero, Math.Atan2(d.Y, d.X));
            return [.. totals.Select(turn.Linear)];
        }

        private Dictionary<int, (Vec2[] Totals, int Number)> Anchors(IReadOnlyList<Vec2> points, string layer)
        {
            var anchors = new Dictionary<int, (Vec2[], int)>();
            foreach (var r in source.Main.Rules.Where(r => r.Layer == layer))
            {
                var i = Enumerable.Range(0, points.Count).MinBy(i => points[i].DistanceTo(r.At));
                if (points[i].DistanceTo(r.At) < 0.5 && TotalsOf(r.Number) is { } totals) anchors[i] = (totals, r.Number);
            }
            return anchors;
        }

        private Vec2[][] RulePlaces(IReadOnlyList<Vec2> ring, IReadOnlyList<int> corners, bool sew, Dictionary<int, int> forced)
        {
            var anchors = Anchors(ring, sew ? "14" : "1");
            if (anchors.Count > 0)
            {
                foreach (var (i, a) in anchors) forced[i] = a.Number;
                return Grown(ring, anchors, closed: true);
            }
            var cut = source.Main.Cut.ToList();
            Insert(cut, sew: false);
            anchors = Anchors(cut, "1");
            var moved = Grown(cut, anchors, closed: true);
            foreach (var c in corners)
                if (anchors.Count > 0 && anchors.Keys.MinBy(a => cut[a].DistanceTo(ring[c])) is var a && Polyline.Closest([.. cut, cut[0]], ring[c]).Distance * 4 + 0.5 >= cut[a].DistanceTo(ring[c]))
                    forced[c] = anchors[a].Number;
            return [.. moved.Select(m => Carried(cut, m, ring, corners))];
        }

        /// <summary>Sitio de cada punto en cada talla: los que tienen regla, donde ella dice; los de en medio, en proporción al camino.</summary>
        private Vec2[][] Grown(IReadOnlyList<Vec2> points, IReadOnlyDictionary<int, (Vec2[] Totals, int Number)> anchors, bool closed)
        {
            var n = points.Count;
            var shift = Enumerable.Range(0, sizes).Select(_ => new Vec2[n]).ToArray();
            var at = anchors.Keys.Order().ToArray();
            for (var a = 0; a < at.Length; a++)
            {
                var (from, to) = (at[a], at[(a + 1) % at.Length]);
                for (var k = 0; k < sizes; k++) shift[k][from] = anchors[from].Totals[k];
                if (!closed && a == at.Length - 1)
                {
                    // Línea abierta: por fuera de los puntos con regla, como el último.
                    for (var i = to; i >= 0 && a >= 0; i--) if (i < at[0]) for (var k = 0; k < sizes; k++) shift[k][i] = anchors[at[0]].Totals[k];
                    for (var i = from + 1; i < n; i++) for (var k = 0; k < sizes; k++) shift[k][i] = anchors[from].Totals[k];
                    break;
                }
                var path = new List<int> { from };
                for (var i = (from + 1) % n; i != to; i = (i + 1) % n) path.Add(i);
                path.Add(to);
                var length = path.Zip(path.Skip(1)).Sum(p => points[p.First].DistanceTo(points[p.Second]));
                var walked = 0.0;
                for (var i = 1; i < path.Count - 1; i++)
                {
                    walked += points[path[i - 1]].DistanceTo(points[path[i]]);
                    var t = length < 1e-9 ? 0 : walked / length;
                    for (var k = 0; k < sizes; k++) shift[k][path[i]] = anchors[from].Totals[k] * (1 - t) + anchors[to].Totals[k] * t;
                }
            }
            return [.. shift.Select(s => points.Zip(s, (p, by) => p + by).ToArray())];
        }

        // ── Líneas de dentro, piquetes, taladros ─────────────────────────

        /// <summary>Líneas que son el borde de un hueco (0.54), con su margen.</summary>
        private readonly List<(int LineId, double SeamMm)> holeLines = [];

        /// <summary>De la costura de un hueco a su corte.</summary>
        private double HoleSeamOf(IReadOnlyList<Vec2> sewn)
        {
            var middle = (sewn[0] + sewn[1]) * 0.5;
            var cuts = source.Block.Entities.Where(e => e.Layer == "11" && e.IsRing).Select(e => e.Points.Append(e.Points[0]).Select(source.Map.Apply).ToArray());
            var gap = cuts.Where(c => Polygon.Contains(sewn, c[0])).Select(c => Polyline.Closest(c, middle).Distance).DefaultIfEmpty(0).Min();
            return Math.Round(gap * 2, MidpointRounding.AwayFromZero) / 2;
        }

        private List<InternalLine> Internals()
        {
            var made = new List<InternalLine>();
            var alone = false;
            for (var i = 0; i < source.Main.Inner.Count; i++)
            {
                var (layer, points) = source.Main.Inner[i];
                // La línea de espejo sobre el borde (0.49): el archivo trae media pieza, y eso es una pieza simétrica.
                if (IsMirrorEdge(layer, points)) continue;
                var mine = source.Main.Inner.Where(x => x.Layer == layer).ToList();
                var order = mine.FindIndex(x => ReferenceEquals(x.Points, points));
                Vec2[][] places;
                if (ByRules)
                {
                    var anchors = Anchors(points, layer);
                    places = Grown(points, anchors, closed: false);
                }
                else
                {
                    var known = new Vec2[]?[sizes];
                    for (var k = 0; k < sizes; k++)
                    {
                        if (source.Shapes[k] is not { } shape) continue;
                        if (k == source.Reference)
                        {
                            known[k] = [.. points];
                            continue;
                        }
                        var theirs = shape.Inner.Where(x => x.Layer == layer).Select(x => x.Points).ToList();
                        var pair = theirs.Count == mine.Count ? theirs[order]
                            : theirs.Where(t => Middle(t).DistanceTo(Middle(points)) < 40 && Math.Abs(Polyline.Length(t) - Polyline.Length(points)) < 0.3 * Polyline.Length(points) + 10).MinBy(t => Middle(t).DistanceTo(Middle(points)));
                        if (pair is null) alone = true;
                        else known[k] = NestMatch.Open(points, pair);
                    }
                    places = NestMatch.Fill(known);
                }
                var closed = points.Count > 3 && points[0].NearlyEquals(points[^1], 1e-6);
                var line = new GradedLines(places, doc.Sizes, CurveToleranceMm) { Loop = closed ? points.Count - 1 : null };
                int[] turns = [.. NestMatch.CornersOf(points, 20, closed: false)];
                line.Add([.. Enumerable.Range(0, points.Count)], [0, .. turns, points.Count - 1], turns);
                var command = line.Create("Línea interna");
                stack.Execute(command);
                if (layer is "11" or "14" && closed) holeLines.Add((command.CreatedLineIds[0], layer == "14" ? HoleSeamOf(points) : 0));
                made.Add(new InternalLine(command.CreatedLineIds[0], layer == "6"));
            }
            if (alone) warnings.Add("Alguna línea de dentro no está en todas las tallas.");
            return made;

            static Vec2 Middle(IReadOnlyList<Vec2> pts) => new(pts.Average(p => p.X), pts.Average(p => p.Y));
        }

        /// <summary>Regla de un punto suelto (taladro) según dónde está en cada talla.</summary>
        private Vec2[]? DotSteps(Vec2 at, int index, string layer, Func<Shape, IReadOnlyList<Vec2>> dots)
        {
            if (DotPlaces(at, index, layer, dots) is not { } places) return null;
            var steps = Steps(places, doc.Sizes);
            return steps.All(s => s.Length < 1e-4) ? null : steps;
        }

        private Vec2[]? DotPlaces(Vec2 at, int index, string layer, Func<Shape, IReadOnlyList<Vec2>> dots)
        {
            if (doc.Sizes.StepCount == 0) return null;
            if (ByRules)
                return source.Main.Rules.Where(r => r.Layer == layer && r.At.DistanceTo(at) < 0.05).Select(r => TotalsOf(r.Number)).FirstOrDefault(t => t is not null)?.Select(t => at + t).ToArray();
            var count = dots(source.Main).Count;
            var known = source.Shapes.Select(s => s is not null && dots(s) is var d && d.Count == count ? new[] { d[index] } : null).ToArray();
            return known.Count(k => k is not null) < 2 ? null : [.. NestMatch.Fill(known).Select(p => p[0])];
        }

        private bool IsMirrorEdge(string layer, IReadOnlyList<Vec2> points)
        {
            if (layer != "6" || points.Count < 2) return false;
            Vec2[] ring = [.. source.Main.Cut, source.Main.Cut[0]];
            return new[] { 0.02, 0.25, 0.5, 0.75, 0.98 }.All(t => Polyline.Closest(ring, points[0] + (points[^1] - points[0]) * t).Distance < 0.5);
        }

        private PieceEntity Finished(PatternDocument d, PieceEntity piece, bool sew, IReadOnlyList<InternalLine> internals)
        {
            var edges = piece.Edges.Select(e => (e.LineId, Poly: d.LinePolyline(d.LineOf(e.LineId)))).ToArray();
            // Margen de cada costura: lo que hay de ella al corte por el medio (cada una puede llevar el suyo).
            var seams = new double[edges.Length];
            if (sew)
            {
                Vec2[] cut = [.. source.Main.Cut, source.Main.Cut[0]];
                for (var i = 0; i < edges.Length; i++)
                {
                    var length = Polyline.Length(edges[i].Poly);
                    var gaps = new[] { 0.35, 0.5, 0.65 }.Select(t => Polyline.Closest(cut, Polyline.AtDistance(edges[i].Poly, length * t).Point).Distance).Order().ToArray();
                    seams[i] = Math.Round(gaps[1] * 2, MidpointRounding.AwayFromZero) / 2;
                    if (PieceEntity.ValidateSeam(seams[i]) is not null) seams[i] = 0;
                }
            }
            var notches = new List<Notch>();
            foreach (var n in source.Main.Notches)
            {
                var best = edges.Select((e, i) => (e.LineId, Seam: seams[i], Hit: Polyline.Closest(e.Poly, n.At))).MinBy(x => Math.Abs(x.Hit.Distance - x.Seam) + 0.001 * x.Hit.Distance);
                if (best.Hit.Distance <= best.Seam + 1) notches.Add(new Notch(best.LineId, best.Hit.Along, Type: TypeOf(d, n.Layer, n.Wide)));
            }
            var texts = source.Block.Entities.Where(e => e.Layer == "15" && (e.Type is "TEXT" or "MTEXT") && e.Points.Count > 0 && !RuleText().IsMatch(e.Text))
                .Select(e => new Annotation(source.Map.Apply(e.Points[0]), e.Text.Trim(), Math.Clamp(e.Height * source.Map.Linear(new Vec2(0, 1)).Length, 5, 50), PieceEntity.NormalizeAngle(e.Rotation)))
                .Where(a => PieceEntity.ValidateAnnotation(a.Text, a.HeightMm) is null).ToArray();
            var updated = piece.WithSeams(seams).WithNotches(notches).WithInternals(internals).WithAnnotations(texts)
                .WithDrills([.. source.Main.Drills.Select((p, i) => DotPlaces(p, i, "13", s => s.Drills) is { } at ? new Drill(at[doc.Sizes.BaseIndex], 3, DotSteps(p, i, "13", s => s.Drills)) : new Drill(p, 3))]);
            if (source.Block.Entities.FirstOrDefault(e => e.Layer == "7" && e.Points.Count >= 2) is { } grain)
                updated = updated.WithGrain(source.Map.Apply(grain.Points[0]), source.Map.Apply(grain.Points[^1]));
            if (holeLines.Count > 0)
                updated = updated.WithStyle(updated.Style with { HoleSeams = [.. holeLines.Where(h => h.SeamMm > 0).Select(h => new HoleSeam(h.LineId, h.SeamMm))] });
            foreach (var (layer, points) in source.Main.Inner)
            {
                if (!IsMirrorEdge(layer, points)) continue;
                var fold = updated.Edges.Select(x => x.LineId).Where(id => d.LineVertices(d.LineOf(id)).All(v => Polyline.Closest([points[0], points[^1]], v).Distance < 0.5)).ToArray();
                if (fold.Length == 0) continue;
                var mirrored = updated.WithStyle(updated.Style with { MirrorLineId = fold.MaxBy(id => d.LineLength(d.LineOf(id))) });
                if (d.MirrorProblem(mirrored) is null) return mirrored;
            }
            return updated;
        }

        /// <summary>Forma del piquete según su capa: 4 recto o en V (si tiene ancho), 80 en T, 81 cuadrado, 82 V inclinada, 83 en U.</summary>
        private static int TypeOf(PatternDocument d, string layer, bool wide)
        {
            var shape = layer switch { "80" => NotchShape.T, "81" => NotchShape.Castle, "82" => NotchShape.LeftCheck, "83" => NotchShape.U, _ => wide ? NotchShape.V : NotchShape.Slit };
            return Math.Max(0, d.NotchTypes.ToList().FindIndex(t => t.Shape == shape)) + 1;
        }

        /// <summary>Un piquete sin regla va en proporción por su línea; solo lleva regla el que en el archivo está en otro sitio.</summary>
        private void GradeNotches(int pieceId)
        {
            if (doc.Sizes.StepCount == 0) return;
            var piece = doc.PieceOf(pieceId);
            for (var i = 0; i < piece.Notches.Count; i++)
            {
                // El que corresponde en el archivo es el que está en el mismo sitio en la talla de referencia.
                var outer = doc.NotchGeometry(piece, piece.Notches[i]).Outer;
                var index = Enumerable.Range(0, source.Main.Notches.Count).MinBy(j => source.Main.Notches[j].At.DistanceTo(outer));
                if (DotPlaces(source.Main.Notches[index].At, index, source.Main.Notches[index].Layer, s => [.. s.Notches.Select(n => n.At)]) is not { } places) continue;
                if (NestPieces.NotchTo(doc, pieceId, i, places) is not { } command) continue;
                stack.Execute(command);
                piece = doc.PieceOf(pieceId);
            }
        }

        // ── Avisos ───────────────────────────────────────────────────────

        private void Missing()
        {
            if (ByRules || !source.Several) return;
            var missing = Enumerable.Range(0, sizes).Where(k => source.Shapes[k] is null).Select(k => doc.Sizes.Names[k]).ToArray();
            if (missing.Length == 0) return;
            warnings.Add(!nest ? $"Solo viene en la talla {doc.Sizes.Names[source.Reference]}: es igual en todas."
                : $"No trae {SizeTable.InWords(missing)}: se {(missing.Length == 1 ? "ha" : "han")} calculado con las que sí trae.");
        }

        /// <summary>Se compara cada talla con el contorno del archivo: si algo no ha casado bien, se dice cuál y cuánto.</summary>
        private void Check(int pieceId, bool sew)
        {
            if (!nest) return;
            for (var k = 0; k < sizes; k++)
            {
                if (source.Shapes[k] is not { } shape || (sew && shape.Sew is null)) continue;
                var sized = doc.ForSize(k);
                var made = sized.PieceSewLine(sized.PieceOf(pieceId));
                var file = sew ? shape.Sew! : shape.Cut;
                Vec2[] closed = [.. made, made[0]], closedFile = [.. file, file[0]];
                var apart = Math.Max(file.Max(p => Polyline.Closest(closed, p).Distance), made.Where((_, i) => i % 4 == 0).Max(p => Polyline.Closest(closedFile, p).Distance));
                if (apart > 1.5) warnings.Add($"En la talla {doc.Sizes.Names[k]} el contorno se separa hasta {(apart / 10).ToString("0.0", CultureInfo.GetCultureInfo("es-ES"))} cm del archivo: compruébala.");
            }
        }
    }

    /// <summary>Bloques y entidades sueltas del archivo.</summary>
    private static (Dictionary<string, Block> Blocks, List<Entity> Entities) Parse(string text)
    {
        var pairs = Pairs(text);
        var blocks = new Dictionary<string, Block>(StringComparer.OrdinalIgnoreCase);
        var entities = new List<Entity>();
        for (var i = 0; i < pairs.Count; i++)
        {
            if (pairs[i] is not (0, "SECTION") || i + 1 >= pairs.Count) continue;
            var section = pairs[i + 1].Value;
            i += 2;
            if (section == "BLOCKS")
            {
                Block? current = null;
                while (i < pairs.Count && pairs[i] is not (0, "ENDSEC"))
                {
                    if (pairs[i] is (0, "BLOCK"))
                    {
                        current = new Block();
                        i++;
                        while (i < pairs.Count && pairs[i].Code != 0)
                        {
                            if (pairs[i].Code == 2) current.Name = pairs[i].Value;
                            i++;
                        }
                        continue;
                    }
                    if (pairs[i] is (0, "ENDBLK"))
                    {
                        if (current is not null && current.Name.Length > 0) blocks[current.Name] = current;
                        current = null;
                        i++;
                        while (i < pairs.Count && pairs[i].Code != 0) i++;
                        continue;
                    }
                    var e = ReadEntity(pairs, ref i);
                    if (e is not null) current?.Entities.Add(e);
                }
            }
            else if (section == "ENTITIES")
            {
                while (i < pairs.Count && pairs[i] is not (0, "ENDSEC"))
                {
                    var e = ReadEntity(pairs, ref i);
                    if (e is not null) entities.Add(e);
                }
            }
        }
        return (blocks, entities);
    }

    private sealed class Entity
    {
        public string Type = "";
        public string Layer = "";
        public List<Vec2> Points = [];
        public bool Closed;
        public string Text = "";
        public string Name = "";
        public Vec2 Scale = new(1, 1);
        public double Rotation;
        public double Width;
        public double Height;

        /// <summary>Contorno: una línea de al menos tres puntos que se cierra (con su marca, o repitiendo el primero al final).</summary>
        public bool IsRing => Points.Count >= 3 && (Type is "POLYLINE" or "LWPOLYLINE") && (Closed || (Points.Count >= 4 && Points[0].NearlyEquals(Points[^1], 1e-6)));
    }

    private sealed class Block
    {
        public string Name = "";
        public List<Entity> Entities = [];

        public string? Info(string key) => Entities.Where(e => e.Type is "TEXT" or "MTEXT")
            .Select(e => e.Text.Trim()).FirstOrDefault(t => t.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase)) is { } t
            ? t[(key.Length + 1)..].Trim() : null;
    }

    /// <summary>Sin puntos repetidos seguidos (ni el último igual al primero si es cerrado).</summary>
    private static List<Vec2> Clean(IEnumerable<Vec2> pts, bool closed = true)
    {
        var list = new List<Vec2>();
        foreach (var p in pts)
            if (list.Count == 0 || !list[^1].NearlyEquals(p, 1e-6)) list.Add(p);
        if (closed && list.Count > 1 && list[0].NearlyEquals(list[^1], 1e-6)) list.RemoveAt(list.Count - 1);
        return list;
    }

    private static List<(int Code, string Value)> Pairs(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var list = new List<(int, string)>();
        for (var i = 0; i + 1 < lines.Length; i += 2)
        {
            if (!int.TryParse(lines[i].Trim(), NumberStyles.Integer, Inv, out var code)) throw new ArgumentException("No es un archivo DXF de texto (los DXF binarios no se leen).");
            list.Add((code, lines[i + 1].Trim()));
        }
        return list;
    }

    private static double D(string v) => double.TryParse(v, NumberStyles.Float, Inv, out var d) && double.IsFinite(d)
        ? d : throw new ArgumentException($"Número no válido en el DXF: «{v}».");

    /// <summary>Lee una entidad (desde su «0 TIPO») y deja <paramref name="i"/> en el siguiente «0».</summary>
    private static Entity? ReadEntity(List<(int Code, string Value)> pairs, ref int i)
    {
        var type = pairs[i].Value;
        i++;
        var e = new Entity { Type = type };
        double? x = null, x2 = null, y2 = null;
        while (i < pairs.Count && pairs[i].Code != 0)
        {
            var (c, v) = pairs[i];
            switch (c)
            {
                case 8: e.Layer = v; break;
                case 1: e.Text = v; break;
                case 2: e.Name = v; break;
                case 70: e.Closed = (int.TryParse(v, out var f) ? f : 0) % 2 == 1; break;
                case 39: e.Width = D(v); break;
                case 40: e.Height = D(v); break;
                case 41: e.Scale = e.Scale with { X = D(v) }; break;
                case 42: e.Scale = e.Scale with { Y = D(v) }; break;
                case 50: e.Rotation = D(v); break;
                case 10: x = D(v); break;
                case 20 when x is double px:
                    e.Points.Add(new Vec2(px, D(v)));
                    x = null;
                    break;
                case 11: x2 = D(v); break;
                case 21: y2 = D(v); break;
            }
            i++;
        }
        switch (type)
        {
            case "LINE" when x2 is double ex && y2 is double ey:
                e.Points.Add(new Vec2(ex, ey));
                return e;
            case "POLYLINE":
                e.Points.Clear(); // el 10/20 de la cabecera no es un vértice
                while (i < pairs.Count && pairs[i] is (0, "VERTEX"))
                {
                    i++;
                    double? vx = null;
                    while (i < pairs.Count && pairs[i].Code != 0)
                    {
                        if (pairs[i].Code == 10) vx = D(pairs[i].Value);
                        else if (pairs[i].Code == 20 && vx is double v) e.Points.Add(new Vec2(v, D(pairs[i].Value)));
                        i++;
                    }
                }
                if (i < pairs.Count && pairs[i] is (0, "SEQEND"))
                {
                    i++;
                    while (i < pairs.Count && pairs[i].Code != 0) i++;
                }
                return e;
            case "LWPOLYLINE" or "POINT" or "TEXT" or "MTEXT" or "INSERT" or "LINE":
                return e;
            default:
                return null;
        }
    }
}

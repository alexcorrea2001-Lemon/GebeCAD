using System.Globalization;
using System.Text;
using GebeCAD.Core.Commands;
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

/// <summary>Resultado de importar: el documento y una nota de lo que se ha importado y lo que no.</summary>
public sealed record DxfImport(PatternDocument Document, string Note);

/// <summary>
/// DXF AAMA / ASTM (0.22), escrito a partir de las descripciones públicas del formato (no se ha probado contra
/// AccuMark). Una pieza por bloque, en mm («Units: METRIC»), con las capas: 1 corte y textos de la pieza, 2 puntos de
/// esquina, 3 puntos de curva, 4 piquetes, 6 lomo, 7 hilo, 8 líneas internas, 13 taladros, 14 costura, 15 anotaciones;
/// en ASTM, además, 84/85/87 (copias de validación del contorno, internas y costura).
/// </summary>
public static class AamaDxf
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ── Exportar ─────────────────────────────────────────────────────────

    public static string Write(PatternDocument doc, DxfOptions options, DateTime when)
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

        var sizes = options.AllSizes ? Enumerable.Range(0, doc.Sizes.Count).ToArray() : [doc.Sizes.BaseIndex];
        var blocks = new List<string>();
        w.Pair(0, "SECTION");
        w.Pair(2, "BLOCKS");
        var used = new HashSet<string>();
        foreach (var piece in doc.PiecesOnTable)
            foreach (var k in sizes)
            {
                var name = BlockName(piece.Name, doc.Sizes.Names[k], used);
                if (!WriteBlock(w, doc, piece, k, name, options)) continue;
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
            "Grade Rule Table: ",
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

    private static bool WriteBlock(Writer w, PatternDocument doc, PieceEntity basePiece, int sizeIndex, string blockName, DxfOptions options)
    {
        var sized = doc.ForSize(sizeIndex);
        var piece = sized.FindPiece(basePiece.Id)!;
        IReadOnlyList<Vec2> cut;
        try
        {
            cut = Polyline.Dedupe(sized.PieceCutLine(piece));
        }
        catch (ArgumentException)
        {
            return false;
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
        cut = WithVertices(cut, notches);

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

        if (piece.SeamMm.Any(s => s > 0))
        {
            var sew = Polyline.Dedupe(sized.PieceSewLine(piece)).ToArray();
            if (sew.Length > 1 && sew[0].NearlyEquals(sew[^1], 1e-9)) sew = sew[..^1];
            w.Poly("14", sew, closed: true);
            if (options.Flavor == DxfFlavor.Astm) w.Poly("87", sew, closed: true);
        }
        foreach (var i in piece.Internals)
        {
            if (sized.FindLine(i.LineId) is not { } line) continue;
            var poly = sized.LinePolyline(line);
            if (i.Fold)
            {
                w.Line("6", poly[0], poly[^1]);
                continue;
            }
            w.Poly("8", poly, closed: false);
            if (options.Flavor == DxfFlavor.Astm) w.Poly("85", poly, closed: false);
        }
        w.Line("7", piece.GrainStart, piece.GrainEnd);
        foreach (var d in piece.Drills) w.Dot("13", d.Position);
        foreach (var a in piece.Annotations) w.Text("15", a.Position, Math.Max(a.HeightMm, 3), Ascii(doc.AnnotationText(piece, a)));

        // Texto de la pieza.
        var cutInfo = doc.Model.CutOf(piece.Id);
        var qty = cutInfo?.Quantity ?? 1;
        var quantity = options.Flavor == DxfFlavor.Astm
            ? (cutInfo?.Pairs == true ? $"{qty / 2},{qty / 2}" : $"{qty},0")
            : qty.ToString(Inv);
        var at = Polygon.Centroid(cut);
        var texts = new List<string> { $"Piece Name: {Ascii(piece.Name)}", $"Size: {Ascii(doc.Sizes.Names[sizeIndex])}", $"Quantity: {quantity}" };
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

    // ── Importar ─────────────────────────────────────────────────────────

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
    }

    private sealed class Block
    {
        public string Name = "";
        public List<Entity> Entities = [];

        public string? Info(string key) => Entities.Where(e => e.Type is "TEXT" or "MTEXT")
            .Select(e => e.Text.Trim()).FirstOrDefault(t => t.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase)) is { } t
            ? t[(key.Length + 1)..].Trim() : null;
    }

    /// <summary>
    /// Lee un DXF AAMA/ASTM. Importa la talla base de cada pieza (contorno, costura, piquetes, hilo, taladros, líneas
    /// internas y nombre); las demás tallas del archivo no se convierten en escalado.
    /// </summary>
    public static DxfImport Read(string text)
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

        var style = new Block { Entities = entities };
        var factor = (style.Info("Units") ?? "METRIC").StartsWith("ENGLISH", StringComparison.OrdinalIgnoreCase) ? 25.4 : 1;
        var sample = style.Info("Sample Size");

        // Piezas: bloques con un contorno cerrado en la capa 1, colocados con su INSERT (o en su sitio si no lo hay).
        var inserts = entities.Where(e => e.Type == "INSERT").ToList();
        var placed = new List<(Block Block, Func<Vec2, Vec2> Map)>();
        foreach (var b in blocks.Values.Where(b => b.Entities.Any(e => e.Layer == "1" && e.Closed && e.Points.Count >= 3)))
        {
            var ins = inserts.FirstOrDefault(x => string.Equals(x.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            Func<Vec2, Vec2> map = ins is null
                ? p => p * factor
                : p =>
                {
                    var s = new Vec2(p.X * ins.Scale.X, p.Y * ins.Scale.Y);
                    var (c, sn) = (Math.Cos(ins.Rotation * Math.PI / 180), Math.Sin(ins.Rotation * Math.PI / 180));
                    return (new Vec2(s.X * c - s.Y * sn, s.X * sn + s.Y * c) + ins.Points[0]) * factor;
                };
            placed.Add((b, map));
        }
        // Piezas sueltas en ENTITIES (sin bloques): cada polilínea cerrada de la capa 1 es una pieza.
        if (placed.Count == 0)
            foreach (var e in entities.Where(e => e.Layer == "1" && e.Closed && e.Points.Count >= 3))
                placed.Add((new Block { Name = "Pieza", Entities = [e] }, p => p * factor));
        if (placed.Count == 0) throw new ArgumentException("El archivo no tiene piezas: no hay ningún contorno cerrado en la capa 1.");

        // De cada pieza, la talla base (o la primera que aparezca).
        var groups = placed.GroupBy(p => p.Block.Info("Piece Name") ?? p.Block.Name).ToList();
        var sizeNames = placed.Select(p => p.Block.Info("Size")).OfType<string>().Distinct().ToList();
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var skipped = 0;
        var imported = 0;
        foreach (var g in groups)
        {
            var chosen = g.FirstOrDefault(p => sample is not null && p.Block.Info("Size") == sample);
            if (chosen.Block is null) chosen = g.First();
            skipped += g.Count() - 1;
            if (ImportPiece(stack, chosen.Block, chosen.Map, g.Key)) imported++;
        }
        if (imported == 0) throw new ArgumentException("No se ha podido leer ninguna pieza del archivo.");

        // Tabla de tallas del archivo, con la base en la talla de muestra (si cuadra).
        if (sizeNames.Count > 0 && sizeNames.All(n => n.Length > 0))
        {
            var baseIndex = sample is null ? 0 : sizeNames.IndexOf(sample);
            if (baseIndex >= 0 && SizeTable.Validate(sizeNames, baseIndex) is null)
                stack.Execute(new SetSizeTableCommand(sizeNames, baseIndex));
        }
        var note = $"Importadas {imported} pieza{(imported == 1 ? "" : "s")}" + (doc.Sizes.Count > 0 ? $" en la talla base ({doc.Sizes.BaseName})" : "") + ".";
        if (skipped > 0) note += $" Las otras tallas del archivo ({skipped} bloques) no se convierten en escalado: habrá que escalar aquí.";
        return new DxfImport(doc, note);
    }

    private static bool ImportPiece(UndoStack stack, Block b, Func<Vec2, Vec2> map, string name)
    {
        var doc = stack.Document;
        var cutE = b.Entities.Where(e => e.Layer == "1" && e.Closed && e.Points.Count >= 3).MaxBy(e => Math.Abs(Polygon.SignedArea(e.Points)))!;
        var sewE = b.Entities.Where(e => e.Layer == "14" && e.Closed && e.Points.Count >= 3).MaxBy(e => Math.Abs(Polygon.SignedArea(e.Points)));
        var cut = Clean(cutE.Points.Select(map));
        var outline = sewE is null ? cut : Clean(sewE.Points.Select(map));
        if (outline.Count < 3 || Math.Abs(Polygon.SignedArea(outline)) < 1) return false;
        var turns = b.Entities.Where(e => e.Layer == "2" && e.Type == "POINT").Select(e => map(e.Points[0])).ToList();
        var notches = b.Entities.Where(e => e.Layer == "4").Select(e => map(e.Points[0])).ToList();

        // Esquinas: las de la capa 2 que están en el contorno; si no hay, donde gira más de 30°.
        var corners = new List<int>();
        for (var i = 0; i < outline.Count; i++)
            if (turns.Any(t => t.DistanceTo(outline[i]) < 0.05)) corners.Add(i);
        if (corners.Count < 2)
        {
            corners.Clear();
            for (var i = 0; i < outline.Count; i++)
            {
                var n = outline.Count;
                var a = (outline[i] - outline[(i - 1 + n) % n]).Normalized();
                var c = (outline[(i + 1) % n] - outline[i]).Normalized();
                if (Math.Acos(Math.Clamp(a.X * c.X + a.Y * c.Y, -1, 1)) > 30 * Math.PI / 180) corners.Add(i);
            }
        }
        if (corners.Count < 2) corners = [0, outline.Count / 2];

        // Un tramo por cada dos esquinas seguidas: recta si no hay puntos entre medias, curva si los hay.
        var lines = new List<(LineKind, IReadOnlyList<VertexRef>)>();
        for (var k = 0; k < corners.Count; k++)
        {
            var (from, to) = (corners[k], corners[(k + 1) % corners.Count]);
            var idx = new List<int> { from };
            for (var j = (from + 1) % outline.Count; j != to; j = (j + 1) % outline.Count) idx.Add(j);
            idx.Add(to);
            lines.Add((idx.Count == 2 ? LineKind.Straight : LineKind.Curve, idx.Select(VertexRef.New).ToArray()));
        }
        var geometry = new AddGeometryCommand(outline, lines, "Importar DXF");
        stack.Execute(geometry);
        var seam = 0.0;
        if (sewE is not null)
        {
            var closedSew = outline.Append(outline[0]).ToArray();
            var distances = cut.Select(p => Polyline.Closest(closedSew, p).Distance).OrderBy(d => d).ToArray();
            seam = Math.Round(distances[distances.Length / 2] * 2, MidpointRounding.AwayFromZero) / 2;
            if (PieceEntity.ValidateSeam(seam) is not null) seam = 0;
        }

        // Líneas internas (8) y lomo (6).
        var internalIds = new List<(int Id, bool Fold)>();
        foreach (var e in b.Entities.Where(e => (e.Layer == "8" || e.Layer == "6") && e.Points.Count >= 2 && e.Type != "POINT"))
        {
            var pts = Clean(e.Points.Select(map), closed: false);
            if (pts.Count < 2) continue;
            var cmd = new AddGeometryCommand(pts, [(pts.Count == 2 ? LineKind.Straight : LineKind.Curve, Enumerable.Range(0, pts.Count).Select(VertexRef.New).ToArray())], "Línea interna");
            stack.Execute(cmd);
            internalIds.Add((cmd.CreatedLineIds[0], e.Layer == "6"));
        }
        var create = new CreatePieceCommand(geometry.CreatedLineIds, name, seam);
        stack.Execute(create);
        var pieceId = create.CreatedId;

        var grainE = b.Entities.FirstOrDefault(e => e.Layer == "7" && e.Points.Count >= 2);
        var drills = b.Entities.Where(e => e.Layer == "13").Select(e => map(e.Points[0])).ToArray();
        stack.Execute(new ApplyEditCommand("Importar DXF", d =>
        {
            var piece = d.PieceOf(pieceId);
            var edges = piece.Edges.Select(e => (e.LineId, Poly: d.LinePolyline(d.LineOf(e.LineId)))).ToArray();
            var notchList = new List<Notch>();
            foreach (var n in notches)
            {
                var best = edges.Select(e => (e.LineId, Hit: Polyline.Closest(e.Poly, n))).MinBy(x => x.Hit.Distance);
                if (best.Hit.Distance <= Math.Max(seam, 0) + 1) notchList.Add(new Notch(best.LineId, best.Hit.Along));
            }
            var updated = piece.WithNotches(notchList)
                .WithDrills(drills.Select(p => new Drill(p, 3)).ToArray())
                .WithInternals(internalIds.Select(i => new InternalLine(i.Id, i.Fold)).ToArray());
            if (grainE is not null) updated = updated.WithGrain(map(grainE.Points[0]), map(grainE.Points[^1]));
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(updated);
            return batch;
        }));
        return true;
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
        void Props()
        {
            while (i < pairs.Count && pairs[i].Code != 0)
            {
                var (c, v) = pairs[i];
                switch (c)
                {
                    case 8: e.Layer = v; break;
                    case 1: e.Text = v; break;
                    case 2: e.Name = v; break;
                    case 70: e.Closed = (int.TryParse(v, out var f) ? f : 0) % 2 == 1; break;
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
        }
        Props();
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

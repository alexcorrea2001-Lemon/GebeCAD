using System.Globalization;
using System.Text;
using System.Text.Json;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.IO;

/// <summary>Formato nativo .gbc: JSON UTF-8 versionado. Todo archivo se valida entero antes de usarlo.</summary>
public static class GbcSerializer
{
    public const int FormatVersion = 32;

    /// <summary>Cómo se escribe el día y la hora en que se tocó una pieza.</summary>
    private const string TouchedFormat = "yyyy-MM-dd HH:mm";
    private const int MaxPieceItems = 10_000;
    private const int MaxLinePoints = 10_000;
    public const long MaxBytes = 50L * 1024 * 1024;
    private const int MaxNameLength = 200;

    public static string Serialize(PatternDocument doc)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true })) Write(w, doc);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static void Write(Utf8JsonWriter w, PatternDocument doc)
    {
        w.WriteStartObject();
        w.WriteNumber("formatVersion", FormatVersion);
        w.WriteString("units", "mm");
        w.WriteNumber("nextId", doc.NextId);
        w.WriteStartObject("sizes");
        w.WriteStartArray("names");
        foreach (var n in doc.Sizes.Names) w.WriteStringValue(n);
        w.WriteEndArray();
        w.WriteNumber("base", doc.Sizes.BaseIndex);
        w.WriteEndObject();
        // Desde v25: arreglos y tallas especiales.
        w.WriteStartArray("alterations");
        foreach (var a in doc.Alterations)
        {
            w.WriteStartObject();
            w.WriteString("name", a.Name);
            w.WriteStartArray("points");
            foreach (var (id, share) in a.Points.Where(p => doc.FindPoint(p.Key) is not null).OrderBy(p => p.Key))
            {
                w.WriteStartObject();
                w.WriteNumber("point", id);
                w.WriteNumber("x", share.X);
                w.WriteNumber("y", share.Y);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            WriteBySize("measures", "size", a.Measures);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("specialSizes");
        foreach (var s in doc.SpecialSizes)
        {
            w.WriteStartObject();
            w.WriteString("name", s.Name);
            w.WriteString("size", s.Size);
            if (s.Custom) w.WriteBoolean("custom", true);
            WriteBySize("amounts", "alteration", s.Amounts);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        // Desde v27: medidas de la prenda.
        w.WriteStartArray("measures");
        foreach (var m in doc.Measures)
        {
            w.WriteStartObject();
            w.WriteString("name", m.Name);
            w.WriteString("kind", m.Kind.ToString());
            w.WriteNumber("times", m.Times);
            w.WriteNumber("tolerance", m.ToleranceMm);
            w.WriteStartArray("parts");
            foreach (var p in m.Parts)
            {
                w.WriteStartObject();
                w.WriteNumber("from", p.From);
                w.WriteNumber("to", p.To);
                if (p.LineId != 0) w.WriteNumber("line", p.LineId);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            WriteBySize("wanted", "size", m.Wanted);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        void WriteBySize(string list, string key, IReadOnlyDictionary<string, double> values)
        {
            w.WriteStartArray(list);
            foreach (var (name, mm) in values.OrderBy(v => v.Key, StringComparer.Ordinal))
            {
                w.WriteStartObject();
                w.WriteString(key, name);
                w.WriteNumber("mm", mm);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        w.WriteStartArray("notchTypes");
        foreach (var t in doc.NotchTypes)
        {
            w.WriteStartObject();
            w.WriteString("shape", t.Shape.ToString());
            w.WriteNumber("edge", t.EdgeMm);
            w.WriteNumber("inside", t.InsideMm);
            w.WriteNumber("depth", t.DepthMm);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("marks");
        foreach (var id in doc.MarkedPoints) w.WriteNumberValue(id);
        w.WriteEndArray();
        // Desde v17: piezas encogidas o estiradas.
        w.WriteStartArray("shrinks");
        foreach (var p in doc.Pieces)
            if (doc.ShrinkOf(p.Id) is { } m)
            {
                w.WriteStartArray();
                w.WriteNumberValue(p.Id);
                foreach (var v in new[] { m.A, m.B, m.C, m.D }) w.WriteNumberValue(v);
                w.WriteEndArray();
            }
        w.WriteEndArray();
        // Desde v18: cómo se ha movido cada pieza, posiciones guardadas y piezas ancladas.
        void WritePose(int id, Affine2 m)
        {
            w.WriteStartArray();
            w.WriteNumberValue(id);
            foreach (var v in new[] { m.A, m.B, m.C, m.D, m.T.X, m.T.Y }) w.WriteNumberValue(v);
            w.WriteEndArray();
        }
        w.WriteStartArray("poses");
        foreach (var p in doc.Pieces)
            if (doc.PoseOf(p.Id) is var pose && pose != Affine2.Identity) WritePose(p.Id, pose);
        w.WriteEndArray();
        w.WriteStartArray("positions");
        foreach (var saved in doc.Positions)
        {
            w.WriteStartObject();
            w.WriteString("name", saved.Name);
            w.WriteStartArray("pieces");
            foreach (var (id, m) in saved.Poses.OrderBy(x => x.Key))
                if (doc.FindPiece(id) is not null) WritePose(id, m);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("anchored");
        foreach (var p in doc.Pieces)
            if (doc.IsAnchored(p.Id)) w.WriteNumberValue(p.Id);
        w.WriteEndArray();
        // Desde v28: grupos de piezas y cómo estaban las que se guardaron para comparar.
        w.WriteStartArray("groups");
        foreach (var g in doc.Groups)
        {
            w.WriteStartObject();
            w.WriteString("name", g.Name);
            w.WriteStartArray("pieces");
            foreach (var id in g.Pieces) w.WriteNumberValue(id);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("snapshots");
        foreach (var p in doc.Pieces)
            if (doc.SnapshotOf(p.Id) is { } old)
            {
                void WritePlaces(string name, IReadOnlyList<Vec2> places)
                {
                    w.WriteStartArray(name);
                    foreach (var v in places)
                    {
                        w.WriteNumberValue(v.X);
                        w.WriteNumberValue(v.Y);
                    }
                    w.WriteEndArray();
                }
                w.WriteStartObject();
                w.WriteString("when", old.When);
                w.WriteStartArray("pose");
                WritePose(p.Id, old.Pose);
                w.WriteEndArray();
                w.WriteStartArray("lines");
                foreach (var l in old.Lines)
                {
                    w.WriteStartObject();
                    w.WriteNumber("line", l.LineId);
                    if (l.Name is not null) w.WriteString("name", l.Name);
                    if (l.SeamMm is double seam) w.WriteNumber("seam", seam);
                    WritePlaces("points", l.Points);
                    w.WriteStartArray("corners");
                    foreach (var c in l.Corners) w.WriteNumberValue(c);
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                WritePlaces("notches", old.Notches);
                w.WriteEndObject();
            }
        w.WriteEndArray();
        // Desde v20: número y atributos de los puntos; categoría y descripción de las piezas.
        w.WriteStartArray("pointInfos");
        foreach (var p in doc.Points)
            if (doc.InfoOfPoint(p.Id) is var info && info != PointInfo.None)
            {
                w.WriteStartObject();
                w.WriteNumber("id", p.Id);
                if (info.Number is int number) w.WriteNumber("number", number);
                if (info.Attributes.Length > 0) w.WriteString("attributes", info.Attributes);
                // Desde v32: la línea de hilo con la que escala.
                if (info.GrainLineId is int grain && doc.FindLine(grain) is not null) w.WriteNumber("grainLine", grain);
                w.WriteEndObject();
            }
        w.WriteEndArray();
        w.WriteStartArray("pieceInfos");
        foreach (var p in doc.Pieces)
            if (doc.InfoOfPiece(p.Id) is var info && info != PieceInfo.None)
            {
                w.WriteStartObject();
                w.WriteNumber("id", p.Id);
                w.WriteString("category", info.Category);
                w.WriteString("description", info.Description);
                // Desde v32: su color y cuándo se tocó.
                if (info.Color is { } color) w.WriteString("color", color);
                if (info.Touched is { } touched) w.WriteString("touched", touched.ToString(TouchedFormat, CultureInfo.InvariantCulture));
                w.WriteEndObject();
            }
        w.WriteEndArray();
        // Desde v21: piezas plegadas.
        w.WriteStartArray("folds");
        foreach (var p in doc.Pieces)
            if (doc.FoldOf(p.Id) is { } fold)
            {
                w.WriteStartObject();
                w.WriteNumber("piece", p.Id);
                w.WriteString("kind", fold.Kind.ToString());
                w.WriteStartArray("at");
                foreach (var f in fold.Points)
                {
                    w.WriteStartObject();
                    w.WriteNumber("x", f.At.X);
                    w.WriteNumber("y", f.At.Y);
                    if (f.PointId is int id) w.WriteNumber("point", id);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
        w.WriteEndArray();
        w.WriteStartArray("points");
        foreach (var p in doc.Points)
        {
            w.WriteStartObject();
            w.WriteNumber("id", p.Id);
            w.WriteString("name", p.Name);
            w.WriteNumber("x", p.Position.X);
            w.WriteNumber("y", p.Position.Y);
            if (p.Grade is { } grade)
            {
                w.WriteStartArray("grade");
                foreach (var step in grade)
                {
                    w.WriteStartArray();
                    w.WriteNumberValue(step.X);
                    w.WriteNumberValue(step.Y);
                    w.WriteEndArray();
                }
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
        if (doc.SeamTable.Count > 0)
        {
            w.WriteStartArray("seamTable");
            foreach (var r in doc.SeamTable)
            {
                w.WriteStartObject();
                w.WriteString("name", r.Name);
                w.WriteNumber("seam", r.SeamMm);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        w.WriteStartArray("lines");
        foreach (var l in doc.Lines)
        {
            w.WriteStartObject();
            w.WriteNumber("id", l.Id);
            w.WriteString("kind", l.Kind == LineKind.Curve ? "curve" : "straight");
            if (l.Name is not null) w.WriteString("name", l.Name);
            if (l.Label is not null) w.WriteString("label", l.Label);
            w.WriteStartArray("points");
            foreach (var id in l.PointIds) w.WriteNumberValue(id);
            w.WriteEndArray();
            if (l.Corners.Count > 0)
            {
                w.WriteStartArray("corners");
                foreach (var c in l.Corners) w.WriteNumberValue(c);
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("markers");
        foreach (var m in doc.Markers) WriteMarker(w, m);
        w.WriteEndArray();
        w.WriteString("markerShown", doc.Marker.Fabric);
        if (doc.Marker.Number > 1) w.WriteNumber("markerShownNumber", doc.Marker.Number);
        // Desde v30: los modelos de otros proyectos que van en las marcadas, cada uno con su patrón.
        if (doc.Guests.Count > 0)
        {
            w.WriteStartArray("models");
            foreach (var g in doc.Guests)
            {
                w.WriteStartObject();
                w.WriteNumber("number", g.Number);
                w.WriteString("name", g.Name);
                w.WriteString("path", g.Path);
                if (g.Variant != 0) w.WriteNumber("variant", g.Variant);
                w.WriteStartArray("order");
                foreach (var q in g.Quantities) w.WriteNumberValue(q);
                w.WriteEndArray();
                w.WriteStartArray("fabrics");
                foreach (var (theirs, ours) in g.Fabrics.OrderBy(f => f.Key, StringComparer.Ordinal))
                {
                    w.WriteStartObject();
                    w.WriteString("name", theirs);
                    w.WriteString("here", ours);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WritePropertyName("pattern");
                Write(w, g.Doc);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        w.WriteStartArray("rules");
        foreach (var r in doc.GradeRules)
        {
            w.WriteStartObject();
            w.WriteNumber("number", r.Number);
            w.WriteString("name", r.Name);
            w.WriteStartArray("steps");
            foreach (var step in r.Steps)
            {
                w.WriteStartArray();
                w.WriteNumberValue(step.X);
                w.WriteNumberValue(step.Y);
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("pointRules");
        foreach (var (point, rule) in doc.PointRules.Where(kv => doc.RuleNumberOf(kv.Key) is not null).OrderBy(kv => kv.Key))
        {
            w.WriteStartObject();
            w.WriteNumber("point", point);
            w.WriteNumber("rule", rule);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("dimensions");
        foreach (var d in doc.Dimensions)
        {
            w.WriteStartObject();
            foreach (var (name, end) in new[] { ("start", d.Start), ("end", d.End) })
            {
                w.WriteStartObject(name);
                if (end.PointId is int id) w.WriteNumber("point", id);
                w.WriteNumber("x", end.Position.X);
                w.WriteNumber("y", end.Position.Y);
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
        WriteProduction(w, doc);
        w.WriteStartArray("storedPieces");
        foreach (var id in doc.StoredPieces.Where(id => doc.FindPiece(id) is not null).Order()) w.WriteNumberValue(id);
        w.WriteEndArray();
        w.WriteStartArray("pieces");
        foreach (var pc in doc.Pieces)
        {
            w.WriteStartObject();
            w.WriteNumber("id", pc.Id);
            w.WriteString("name", pc.Name);
            w.WriteStartArray("edges");
            foreach (var e in pc.Edges)
            {
                w.WriteStartObject();
                w.WriteNumber("line", e.LineId);
                w.WriteBoolean("reversed", e.Reversed);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("seams");
            foreach (var sm in pc.SeamMm) w.WriteNumberValue(sm);
            w.WriteEndArray();
            WriteStyle(w, doc, pc);
            w.WriteStartArray("notches");
            foreach (var n in pc.Notches)
            {
                w.WriteStartObject();
                w.WriteNumber("line", n.LineId);
                w.WriteNumber("along", n.AlongMm);
                if (n.Bisector) w.WriteBoolean("bisector", true);
                if (n.Type != 1) w.WriteNumber("type", n.Type);
                if (n.AngleDeg != 0) w.WriteNumber("angle", n.AngleDeg);
                if (n.CrossLineId > 0 && doc.FindLine(n.CrossLineId) is not null) w.WriteNumber("cross", n.CrossLineId);
                if (n.Grade is { } ng && ng.Steps.Count == doc.Sizes.StepCount)
                {
                    // Desde v19: cómo se mueve el piquete en las otras tallas.
                    w.WriteBoolean("gradeFromEnd", ng.FromEnd);
                    w.WriteStartArray("grade");
                    foreach (var step in ng.Steps) w.WriteNumberValue(step);
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (pc.Internals.Count > 0)
            {
                w.WriteStartArray("internals");
                foreach (var i in pc.Internals)
                {
                    w.WriteStartObject();
                    w.WriteNumber("line", i.LineId);
                    w.WriteBoolean("fold", i.Fold);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (pc.Drills.Count > 0)
            {
                w.WriteStartArray("drills");
                foreach (var d in pc.Drills)
                {
                    w.WriteStartObject();
                    w.WriteNumber("x", d.Position.X);
                    w.WriteNumber("y", d.Position.Y);
                    w.WriteNumber("diameter", d.DiameterMm);
                    if (d.OneSide) w.WriteBoolean("oneSide", true);
                    if (d.Grade is { } dg)
                    {
                        // Desde v26: cómo se mueve el taladro en las otras tallas.
                        w.WriteStartArray("grade");
                        foreach (var step in dg)
                        {
                            w.WriteStartArray();
                            w.WriteNumberValue(step.X);
                            w.WriteNumberValue(step.Y);
                            w.WriteEndArray();
                        }
                        w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (pc.Annotations.Count > 0)
            {
                w.WriteStartArray("annotations");
                foreach (var a in pc.Annotations)
                {
                    w.WriteStartObject();
                    w.WriteNumber("x", a.Position.X);
                    w.WriteNumber("y", a.Position.Y);
                    w.WriteString("text", a.Text);
                    w.WriteNumber("height", a.HeightMm);
                    w.WriteNumber("angle", a.AngleDeg);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (pc.Darts.Count > 0)
            {
                w.WriteStartArray("darts");
                foreach (var d in pc.Darts)
                {
                    w.WriteStartObject();
                    w.WriteNumber("apex", d.ApexPointId);
                    w.WriteNumber("legA", d.LegALineId);
                    w.WriteNumber("legB", d.LegBLineId);
                    w.WriteString("press", d.Press == DartPress.TowardA ? "a" : "b");
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (pc.Pleats.Count > 0)
            {
                w.WriteStartArray("pleats");
                foreach (var pl in pc.Pleats)
                {
                    w.WriteStartObject();
                    w.WriteString("kind", pl.Kind switch { PleatKind.Knife => "knife", PleatKind.Box => "box", _ => "inverted" });
                    w.WriteString("reach", pl.Reach switch { PleatReach.EdgeToEdge => "edge", PleatReach.ToPoint => "point", PleatReach.Sewn => "sewn", _ => "floating" });
                    w.WriteNumber("depth", pl.DepthMm);
                    if (pl.DepthEndMm is double end) w.WriteNumber("depthEnd", end);
                    if (pl.SewnMm is double sewn) w.WriteNumber("sewn", sewn);
                    w.WriteString("side", pl.Side == PleatSide.TowardFixed ? "fixed" : "moved");
                    w.WriteStartArray("lines");
                    foreach (var id in pl.LineIds) w.WriteNumberValue(id);
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (pc.Gathers.Count > 0)
            {
                w.WriteStartArray("gathers");
                foreach (var g in pc.Gathers)
                {
                    w.WriteStartObject();
                    w.WriteNumber("start", g.StartPointId);
                    w.WriteNumber("end", g.EndPointId);
                    w.WriteNumber("final", g.FinalMm);
                    if (g.TargetLineId is int target) w.WriteNumber("target", target);
                    w.WriteStartArray("basting");
                    foreach (var id in g.BastingLineIds) w.WriteNumberValue(id);
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            w.WriteStartObject("grain");
            w.WriteNumber("x1", pc.GrainStart.X);
            w.WriteNumber("y1", pc.GrainStart.Y);
            w.WriteNumber("x2", pc.GrainEnd.X);
            w.WriteNumber("y2", pc.GrainEnd.Y);
            w.WriteEndObject();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    public static void Save(PatternDocument doc, string path) =>
        AtomicFileWriter.WriteAllText(path, Serialize(doc));

    public static PatternDocument Load(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxBytes)
            throw new GbcFormatException($"El archivo es demasiado grande (máximo {MaxBytes / (1024 * 1024)} MB).");
        return Deserialize(File.ReadAllText(path, Encoding.UTF8));
    }

    public static PatternDocument Deserialize(string json)
    {
        try
        {
            using var jd = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            return Read(jd.RootElement);
        }
        catch (JsonException ex)
        {
            throw new GbcFormatException("El archivo está dañado o incompleto.", ex);
        }
        catch (ArgumentException ex)
        {
            throw new GbcFormatException($"El archivo no es coherente: {ex.Message}", ex);
        }
    }

    private static PatternDocument Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw Bad("no es un proyecto GEBECAD");

        var version = Int(root, "formatVersion");
        if (version > FormatVersion)
            throw new GbcFormatException("Este proyecto se creó con una versión más reciente de GEBECAD. Actualiza el programa para abrirlo.");
        if (version < 1) throw Bad("versión de formato desconocida");
        if (Str(root, "units") != "mm") throw Bad("unidades no admitidas");

        var doc = new PatternDocument();
        if (version >= 4) doc.Sizes = ReadSizes(Prop(root, "sizes"));
        foreach (var e in Arr(root, "points"))
        {
            var pos = new Vec2(Num(e, "x"), Num(e, "y"));
            var name = Str(e, "name");
            if (name.Length > MaxNameLength) throw Bad("nombre de punto demasiado largo");
            var point = new PointEntity(Id(e), name, pos);
            if (version >= 4 && e.TryGetProperty("grade", out var g))
            {
                point.Grade = ReadGrade(g);
                if (PointEntity.ValidateGrade(point.Grade, doc.Sizes) is not null) throw Bad("regla de escalado no válida");
            }
            doc.InsertPoint(point);
        }
        if (version >= 14)
        {
            var types = Items(root, "notchTypes").Select(t => new NotchType(
                Enum.TryParse<NotchShape>(Str(t, "shape"), out var shape) ? shape : throw Bad("forma de piquete desconocida"),
                Num(t, "edge"), Num(t, "inside"), Num(t, "depth"))).ToArray();
            if (NotchType.Validate(types) is not null) throw Bad("tabla de piquetes no válida");
            doc.SetNotchTypes(types);
            doc.SetMarked(Items(root, "marks").Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var id) && doc.FindPoint(id) is not null
                ? id : throw Bad("marca en un punto que no existe")).ToArray());
        }
        if (version >= 16 && root.TryGetProperty("seamTable", out _))
        {
            var rows = Items(root, "seamTable").Select(r => new SeamRow(Str(r, "name"), Num(r, "seam"))).ToArray();
            if (SeamRow.Validate(rows) is not null) throw Bad("tabla de costuras no válida");
            doc.SetSeamTable(rows);
        }
        foreach (var e in Arr(root, "lines"))
        {
            var line = version == 1
                ? new LineEntity(Id(e), Int(e, "start"), Int(e, "end"))
                : ReadLine(e, version);
            if (version >= 15 && e.TryGetProperty("name", out _))
            {
                var name = Str(e, "name");
                if (LineEntity.ValidateName(name) is not null) throw Bad("nombre de línea no válido");
                line = line.WithName(name);
            }
            if (e.TryGetProperty("label", out _))
            {
                var label = Str(e, "label");
                if (label.Length != 1 || label[0] is < 'A' or > 'Z') throw Bad("etiqueta de línea no válida");
                line = line.WithLabel(label);
            }
            if (LineEntity.ValidatePointCount(line.Kind, line.PointIds.Count) is { } error) throw Bad(error.TrimEnd('.').ToLowerInvariant());
            if (line.PointIds.Any(id => doc.FindPoint(id) is null)) throw Bad("una línea usa un punto que no existe");
            for (var i = 1; i < line.PointIds.Count; i++)
                if (line.PointIds[i] == line.PointIds[i - 1]) throw Bad("una línea repite un punto seguido");
            // Dos rectas entre los mismos puntos no estorban: antes se rechazaba el archivo entero y el trabajo no se podía abrir (0.37.2).
            doc.InsertLine(line);
        }

        if (version >= 3)
            foreach (var e in Arr(root, "pieces")) doc.InsertPiece(ReadPiece(doc, e));

        if (version >= 10)
        {
            DimensionEnd End(JsonElement e)
            {
                int? point = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("point", out _) ? Int(e, "point") : null;
                if (point is <= 0) throw Bad("cota no válida");
                return new DimensionEnd(point, new Vec2(Num(e, "x"), Num(e, "y")));
            }
            var rules = Items(root, "rules").Select(r => new GradeRule(Int(r, "number"), Str(r, "name"), ReadGrade(Prop(r, "steps")))).ToArray();
            foreach (var r in rules) GebeCAD.Core.Commands.GradeRules.Validate(doc, r);
            if (rules.Select(r => r.Number).Distinct().Count() != rules.Length) throw Bad("reglas con el mismo número");
            doc.SetGradeRules(rules);
            foreach (var link in Items(root, "pointRules"))
            {
                var (point, rule) = (Int(link, "point"), Int(link, "rule"));
                if (doc.FindPoint(point) is null || rules.All(r => r.Number != rule)) throw Bad("regla de un punto que no existe");
                doc.SetPointRule(point, rule);
            }
            doc.SetDimensions(Items(root, "dimensions").Select(d => new Dimension(End(Prop(d, "start")), End(Prop(d, "end")))).ToArray());
        }
        if (version >= 25)
        {
            Dictionary<string, double> By(JsonElement e, string list, string key)
            {
                var values = new Dictionary<string, double>();
                foreach (var v in Items(e, list))
                    if (!values.TryAdd(Str(v, key), Num(v, "mm"))) throw Bad("medida repetida");
                return values;
            }
            var alterations = Items(root, "alterations").Select(a =>
            {
                var points = new Dictionary<int, Vec2>();
                foreach (var p in Items(a, "points"))
                    if (doc.FindPoint(Int(p, "point")) is null || !points.TryAdd(Int(p, "point"), new Vec2(Num(p, "x"), Num(p, "y")))) throw Bad("punto de un arreglo no válido");
                return new Alteration(Str(a, "name"), points) { Measures = By(a, "measures", "size") };
            }).ToArray();
            var special = Items(root, "specialSizes").Select(s => new SpecialSize(Str(s, "name"), Str(s, "size"), By(s, "amounts", "alteration")) { Custom = s.TryGetProperty("custom", out var c) && c.ValueKind == JsonValueKind.True }).ToArray();
            if (GebeCAD.Core.Construction.SpecialSizes.Validate(doc, alterations, special) is { } wrong) throw Bad("tallas especiales no válidas (" + wrong.TrimEnd('.') + ")");
            doc.SetSpecial(alterations, special);
            if (version >= 27)
            {
                // Lo que se medía puede no estar ya: se guarda igual y la tabla lo dice.
                var measures = Items(root, "measures").Select(m => new GebeCAD.Core.Production.GarmentMeasure(Str(m, "name"),
                    Enum.TryParse<GebeCAD.Core.Production.MeasureKind>(Str(m, "kind"), out var kind) && Enum.IsDefined(kind) ? kind : throw Bad("medida de un tipo desconocido"),
                    [.. Items(m, "parts").Select(p => new GebeCAD.Core.Production.MeasurePart(Int(p, "from"), Int(p, "to"), p.TryGetProperty("line", out _) ? Int(p, "line") : 0))], Num(m, "times"))
                    { ToleranceMm = Num(m, "tolerance"), Wanted = By(m, "wanted", "size") }).ToArray();
                if (GebeCAD.Core.Production.MeasureTable.Validate(measures) is { } bad) throw Bad("medidas de la prenda no válidas (" + bad.TrimEnd('.') + ")");
                doc.SetMeasures(measures);
            }
        }
        if (version >= 11) ReadProduction(doc, root);
        if (version is >= 11 and < 23) ReadOrder(doc, root);
        if (version >= 12)
        {
            var stored = Items(root, "storedPieces").Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var id) && doc.FindPiece(id) is not null
                ? id : throw Bad("pieza guardada aparte que no existe")).ToArray();
            doc.SetStored(stored);
        }
        if (version >= 23)
        {
            var all = Items(root, "markers").Select(m => ReadMarker(doc, m)).ToArray();
            if (all.Any(m => m.Fabric.Length == 0) || all.Select(m => m.Key).Distinct().Count() != all.Length) throw Bad("marcadas sin tejido o repetidas");
            doc.MarkerState = new(all, new GebeCAD.Core.Markers.MarkerKey(Str(root, "markerShown"), root.TryGetProperty("markerShownNumber", out _) ? Int(root, "markerShownNumber") : 1), version >= 30 && root.TryGetProperty("models", out _) ? ReadGuests(root) : []);
        }
        else if (version >= 5 && root.TryGetProperty("marker", out var old)) ReadOldMarker(doc, ReadMarker(doc, old));
        if (version >= 23) ReadOrder(doc, root);

        var maxId = doc.Points.Select(p => p.Id).Concat(doc.Lines.Select(l => l.Id)).Concat(doc.Pieces.Select(p => p.Id)).DefaultIfEmpty(0).Max();
        var nextId = Int(root, "nextId");
        if (nextId <= maxId) throw Bad("contador de identificadores incoherente");
        doc.NextId = nextId;
        return doc;
    }

    // ── Modelo y orden de producción (formato 11) ───────────────────────

    private static void WriteProduction(Utf8JsonWriter w, PatternDocument doc)
    {
        var m = GebeCAD.Core.Production.Cutting.Pruned(doc, doc.Model);
        w.WriteStartObject("model");
        w.WriteString("reference", m.Reference);
        w.WriteString("description", m.Description);
        w.WriteStartArray("fabrics");
        foreach (var f in m.Fabrics)
        {
            w.WriteStartObject();
            w.WriteString("name", f.Name);
            w.WriteNumber("width", f.WidthMm);
            // Desde v22: datos para el costo.
            if (f.PricePerMetre is double price) w.WriteNumber("price", price);
            if (f.EfficiencyPct is double efficiency) w.WriteNumber("efficiency", efficiency);
            if (f.ExtraPct is double extra) w.WriteNumber("extra", extra);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        // Desde v22: otros gastos de cada prenda.
        w.WriteStartArray("expenses");
        foreach (var e in m.Expenses)
        {
            w.WriteStartObject();
            w.WriteString("name", e.Name);
            w.WriteNumber("amount", e.Amount);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        void WriteCut(int piece, GebeCAD.Core.Production.PieceCut cut)
        {
            w.WriteStartObject();
            w.WriteNumber("piece", piece);
            w.WriteString("fabric", cut.Fabric);
            w.WriteNumber("quantity", cut.Quantity);
            w.WriteBoolean("pairs", cut.Pairs);
            if (cut.Sizes is { } sizes)
            {
                w.WriteStartArray("sizes");
                foreach (var n in sizes) w.WriteStringValue(n);
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        w.WriteStartArray("cuts");
        foreach (var (piece, cut) in m.Cuts.OrderBy(kv => kv.Key)) WriteCut(piece, cut);
        w.WriteEndArray();
        // Desde v31: variantes, con las piezas que no llevan y las que se cortan de otra manera.
        if (m.Variants.Count > 0)
        {
            w.WriteStartArray("variants");
            foreach (var v in m.Variants)
            {
                w.WriteStartObject();
                w.WriteNumber("number", v.Number);
                w.WriteString("name", v.Name);
                w.WriteStartArray("without");
                foreach (var piece in v.Changes.Where(c => c.Value is null).Select(c => c.Key).Order()) w.WriteNumberValue(piece);
                w.WriteEndArray();
                w.WriteStartArray("cuts");
                foreach (var (piece, cut) in v.Changes.OrderBy(c => c.Key)) if (cut is not null) WriteCut(piece, cut);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        w.WriteStartArray("seamsBySize");
        foreach (var e in m.SeamExceptions)
        {
            w.WriteStartObject();
            w.WriteNumber("piece", e.PieceId);
            w.WriteNumber("edge", e.EdgeIndex);
            w.WriteString("from", e.FromSize);
            w.WriteString("to", e.ToSize);
            w.WriteNumber("seam", e.SeamMm);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();

        if (doc.Order is not { } o0) return;
        var o = GebeCAD.Core.Production.Cutting.Pruned(doc, o0);
        w.WriteStartObject("order");
        w.WriteString("number", o.Number);
        w.WriteString("fabric", o.Fabric);
        w.WriteNumber("width", o.WidthMm);
        if (o.LengthMm is { } l) w.WriteNumber("length", l);
        if (o.MaxSpreadMm is { } s) w.WriteNumber("maxSpread", s);
        if (o.MaxPlies is { } p) w.WriteNumber("maxPlies", p);
        if (o.MinEfficiencyPct is { } ef) w.WriteNumber("minEfficiency", ef);
        w.WriteNumber("gap", o.GapMm);
        w.WriteString("direction", o.Direction == GebeCAD.Core.Production.FabricDirection.OneWay ? "oneWay" : "bothWays");
        w.WriteString("match", o.Match switch { GebeCAD.Core.Production.MatchKind.Stripes => "stripes", GebeCAD.Core.Production.MatchKind.Plaid => "plaid", _ => "none" });
        w.WriteStartArray("matchLines");
        foreach (var ml in o.MatchLines)
        {
            w.WriteStartObject();
            w.WriteNumber("piece", ml.PieceId);
            w.WriteNumber("line", ml.LineId);
            if (ml.Number != 0) w.WriteNumber("number", ml.Number);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("quantities");
        foreach (var n in doc.CutSizes.Names.Where(n => o.Quantities.ContainsKey(n)))
        {
            w.WriteStartObject();
            w.WriteString("size", n);
            w.WriteNumber("quantity", o.Quantities[n]);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteString("notes", o.Notes);
        // Desde v31: colores, variantes, otros modelos y los límites de cada tejido.
        if (o.MaxGarments is { } mg) w.WriteNumber("maxGarments", mg);
        if (o.AnyColor) w.WriteBoolean("anyColor", true);
        if (o.ExtraPct != 0) w.WriteNumber("extra", o.ExtraPct);
        w.WriteStartArray("colors");
        foreach (var c in o.Colors) w.WriteStringValue(c);
        w.WriteEndArray();
        w.WriteStartArray("rows");
        foreach (var r in o.Rows)
        {
            w.WriteStartObject();
            w.WriteNumber("model", r.Model);
            w.WriteNumber("color", r.Color);
            w.WriteStartArray("quantities");
            foreach (var (size, q) in r.Quantities)
            {
                w.WriteStartObject();
                w.WriteString("size", size);
                w.WriteNumber("quantity", q);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("fabrics");
        foreach (var f in o.Fabrics)
        {
            w.WriteStartObject();
            w.WriteString("name", f.Name);
            w.WriteNumber("width", f.WidthMm);
            if (f.MaxPlies is { } most) w.WriteNumber("maxPlies", most);
            if (f.MaxSpreadMm is { } table) w.WriteNumber("maxSpread", table);
            if (f.MaxGarments is { } many) w.WriteNumber("maxGarments", many);
            if (f.AnyColor) w.WriteBoolean("anyColor", true);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void ReadProduction(PatternDocument doc, JsonElement root)
    {
        if (root.TryGetProperty("pointInfos", out _))
            foreach (var e in Items(root, "pointInfos"))
            {
                var number = e.TryGetProperty("number", out _) ? Int(e, "number") : (int?)null;
                if (doc.FindPoint(Int(e, "id")) is not { } p || number is < 1 or > PointInfo.MaxNumber) throw Bad("datos de punto no válidos");
                try
                {
                    doc.SetInfo(p.Id, new PointInfo(number, e.TryGetProperty("attributes", out _) ? PointInfo.Clean(Str(e, "attributes")) : "")
                    {
                        GrainLineId = e.TryGetProperty("grainLine", out _) && doc.FindLine(Int(e, "grainLine")) is { } grain ? grain.Id : null,
                    });
                }
                catch (ArgumentException)
                {
                    throw Bad("atributos de punto no válidos");
                }
            }
        if (root.TryGetProperty("pieceInfos", out _))
            foreach (var e in Items(root, "pieceInfos"))
            {
                var (category, description) = (Str(e, "category"), Str(e, "description"));
                if (doc.FindPiece(Int(e, "id")) is not { } p || PieceInfo.Validate(category, description) is not null) throw Bad("datos de pieza no válidos");
                doc.SetInfo(p.Id, new PieceInfo(category, description)
                {
                    Color = e.TryGetProperty("color", out _) ? GebeCAD.Core.Ui.PieceColors.Clean(Str(e, "color")) : null,
                    Touched = e.TryGetProperty("touched", out _) && DateTime.TryParseExact(Str(e, "touched"), TouchedFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var touched) ? touched : null,
                });
            }
        (int Id, Affine2 Pose) ReadPose(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() != 7 || e.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.Number)) throw Bad("posición no válida");
            var v = e.EnumerateArray().Select(x => x.GetDouble()).ToArray();
            var m = new Affine2(v[1], v[2], v[3], v[4], new Vec2(v[5], v[6]));
            // Solo giros y volteos: nada que deforme.
            if (v.Any(x => !double.IsFinite(x)) || !m.T.IsWithinLimits || Math.Abs(Math.Abs(m.A * m.D - m.B * m.C) - 1) > 1e-3 || doc.FindPiece((int)v[0]) is null) throw Bad("posición no válida");
            return ((int)v[0], m);
        }
        if (root.TryGetProperty("poses", out _))
            foreach (var e in Items(root, "poses"))
            {
                var (id, pose) = ReadPose(e);
                doc.SetPose(id, pose);
            }
        if (root.TryGetProperty("folds", out _))
            foreach (var e in Items(root, "folds"))
            {
                var at = Items(e, "at").Select(f => new FoldPoint(new Vec2(Num(f, "x"), Num(f, "y")), f.TryGetProperty("point", out _) ? Int(f, "point") : null)).ToArray();
                if (doc.FindPiece(Int(e, "piece")) is not { } p || !Enum.GetNames<FoldKind>().Contains(Str(e, "kind")) || at.Any(f => !f.At.IsWithinLimits)
                    || !PieceFold.CountFits(Enum.Parse<FoldKind>(Str(e, "kind")), at.Length)) throw Bad("pieza plegada no válida");
                doc.SetFold(p.Id, new PieceFold(Enum.Parse<FoldKind>(Str(e, "kind")), at));
            }
        if (root.TryGetProperty("positions", out _))
            doc.SetPositions(Items(root, "positions").Select(e =>
            {
                var name = Str(e, "name");
                if (name.Length is 0 or > SavedPosition.MaxName) throw Bad("nombre de posición no válido");
                return new SavedPosition(name, Items(e, "pieces").Select(ReadPose).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Pose));
            }).DistinctBy(p => p.Name).ToArray());
        if (root.TryGetProperty("anchored", out _))
            doc.SetAnchored(Items(root, "anchored").Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var id) && doc.FindPiece(id) is not null ? id : throw Bad("pieza anclada no válida")).ToArray());
        if (root.TryGetProperty("groups", out _))
        {
            static int Whole(JsonElement v) => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : throw Bad("número no válido");
            static Vec2[] Places(JsonElement e, string name)
            {
                double[] all = [.. Items(e, name).Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && Math.Abs(d) <= Vec2.MaxAbsCoordinate ? d : throw Bad("coordenada no válida"))];
                if (all.Length % 2 != 0) throw Bad("coordenada no válida");
                return [.. Enumerable.Range(0, all.Length / 2).Select(i => new Vec2(all[2 * i], all[2 * i + 1]))];
            }
            PieceGroup[] groups = [.. Items(root, "groups").Select(g => new PieceGroup(Str(g, "name") is { Length: > 0 and <= PieceGroup.MaxName } name ? name : throw Bad("nombre de grupo no válido"),
                [.. Items(g, "pieces").Select(Whole).Select(id => doc.FindPiece(id)?.Id ?? throw Bad("pieza de un grupo no válida")).Distinct()]))];
            if (groups.SelectMany(g => g.Pieces).GroupBy(id => id).Any(g => g.Count() > 1) || groups.DistinctBy(g => g.Name).Count() != groups.Length) throw Bad("grupos de piezas no válidos");
            doc.SetGroups(groups);
            foreach (var e in Items(root, "snapshots"))
            {
                var (piece, pose) = Items(e, "pose").Select(ReadPose).FirstOrDefault();
                if (doc.FindPiece(piece) is null || Math.Abs(pose.A * pose.D - pose.B * pose.C) < 1e-9) throw Bad("pieza guardada para comparar no válida");
                SnapshotLine[] lines = [.. Items(e, "lines").Select(l =>
                {
                    var points = Places(l, "points");
                    int[] corners = [.. Items(l, "corners").Select(Whole)];
                    if (points.Length < 2 || corners.Any(c => c < 0 || c >= points.Length)) throw Bad("línea guardada para comparar no válida");
                    return new SnapshotLine(Int(l, "line"), l.TryGetProperty("name", out _) ? Str(l, "name") : null, points, corners, Maybe(l, "seam"));
                })];
                if (lines.All(l => l.SeamMm is null)) throw Bad("pieza guardada para comparar sin contorno");
                doc.SetSnapshot(piece, new PieceSnapshot(Str(e, "when"), pose, lines, Places(e, "notches")));
            }
        }
        if (root.TryGetProperty("shrinks", out _))
            foreach (var e in Items(root, "shrinks"))
            {
                if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() != 5 || e.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.Number)) throw Bad("encogido no válido");
                var v = e.EnumerateArray().Select(x => x.GetDouble()).ToArray();
                var m = new Affine2(v[1], v[2], v[3], v[4], Vec2.Zero);
                if (v.Any(x => !double.IsFinite(x)) || Math.Abs(m.A * m.D - m.B * m.C) < 1e-9 || doc.FindPiece((int)v[0]) is null) throw Bad("encogido no válido");
                doc.SetShrink((int)v[0], m);
            }
        if (root.TryGetProperty("model", out var me))
        {
            var fabrics = Items(me, "fabrics").Select(f => new GebeCAD.Core.Production.Fabric(Str(f, "name"), Num(f, "width"),
                Maybe(f, "price"), Maybe(f, "efficiency"), Maybe(f, "extra"))).ToArray();
            static Dictionary<int, GebeCAD.Core.Production.PieceCut?> ReadCuts(JsonElement from)
            {
                var cuts = new Dictionary<int, GebeCAD.Core.Production.PieceCut?>();
                foreach (var c in Items(from, "cuts"))
                {
                    IReadOnlyList<string>? sizes = c.TryGetProperty("sizes", out _)
                        ? Items(c, "sizes").Select(v => v.ValueKind == JsonValueKind.String ? v.GetString()! : throw Bad("talla de corte no válida")).ToArray()
                        : null;
                    if (!cuts.TryAdd(Int(c, "piece"), new GebeCAD.Core.Production.PieceCut(Str(c, "fabric"), Int(c, "quantity"), Bool(c, "pairs"), sizes)))
                        throw Bad("corte de pieza repetido");
                }
                return cuts;
            }
            GebeCAD.Core.Production.GarmentVariant ReadVariant(JsonElement v)
            {
                var changes = ReadCuts(v);
                foreach (var p in Items(v, "without"))
                    if (p.ValueKind != JsonValueKind.Number || !p.TryGetInt32(out var piece) || !changes.TryAdd(piece, null)) throw Bad("pieza de una variante no válida");
                return new(Int(v, "number"), Str(v, "name"), changes);
            }
            var seams = Items(me, "seamsBySize").Select(e => new GebeCAD.Core.Production.SeamException(
                Int(e, "piece"), Int(e, "edge"), Str(e, "from"), Str(e, "to"), Num(e, "seam"))).ToArray();
            var model = new GebeCAD.Core.Production.GarmentModel(Str(me, "reference"), Str(me, "description"), fabrics, ReadCuts(me).ToDictionary(c => c.Key, c => c.Value!), seams)
            {
                Expenses = me.TryGetProperty("expenses", out _) ? [.. Items(me, "expenses").Select(e => new GebeCAD.Core.Production.Expense(Str(e, "name"), Num(e, "amount")))] : [],
                Variants = me.TryGetProperty("variants", out _) ? [.. Items(me, "variants").Select(ReadVariant)] : [],
            };
            if (model.Validate(doc) is { } error) throw Bad("modelo no válido (" + error.TrimEnd('.') + ")");
            doc.SetModel(model);
        }
    }

    /// <summary>La orden. Desde v31 puede pedir prendas de los modelos añadidos, así que se lee después de ellos.</summary>
    private static void ReadOrder(PatternDocument doc, JsonElement root)
    {
        if (root.TryGetProperty("order", out var oe))
        {
            double? Opt(string name) => oe.TryGetProperty(name, out _) ? Num(oe, name) : null;
            static Dictionary<string, int> Many(JsonElement e)
            {
                var quantities = new Dictionary<string, int>();
                foreach (var q in Items(e, "quantities"))
                    if (!quantities.TryAdd(Str(q, "size"), Int(q, "quantity"))) throw Bad("cantidad de talla repetida");
                return quantities;
            }
            static int? Whole(JsonElement e, string name) => e.TryGetProperty(name, out _) ? Int(e, name) : null;
            var order = new GebeCAD.Core.Production.ProductionOrder(
                Str(oe, "number"), Str(oe, "fabric"), Num(oe, "width"), Opt("length"), Opt("maxSpread"),
                oe.TryGetProperty("maxPlies", out _) ? Int(oe, "maxPlies") : null, Opt("minEfficiency"), Num(oe, "gap"),
                Str(oe, "direction") switch { "oneWay" => GebeCAD.Core.Production.FabricDirection.OneWay, "bothWays" => GebeCAD.Core.Production.FabricDirection.BothWays, _ => throw Bad("dirección del tejido no válida") },
                Str(oe, "match") switch { "none" => GebeCAD.Core.Production.MatchKind.None, "stripes" => GebeCAD.Core.Production.MatchKind.Stripes, "plaid" => GebeCAD.Core.Production.MatchKind.Plaid, _ => throw Bad("casado no válido") },
                Items(oe, "matchLines").Select(m => new GebeCAD.Core.Production.MatchLine(Int(m, "piece"), Int(m, "line"), m.TryGetProperty("number", out _) ? Int(m, "number") : 0)).ToArray(),
                Many(oe), Str(oe, "notes"))
            {
                MaxGarments = Whole(oe, "maxGarments"),
                AnyColor = oe.TryGetProperty("anyColor", out _) && Bool(oe, "anyColor"),
                ExtraPct = Opt("extra") ?? 0,
                Colors = oe.TryGetProperty("colors", out _) ? [.. Items(oe, "colors").Select(c => c.ValueKind == JsonValueKind.String ? c.GetString()! : throw Bad("color de la orden no válido"))] : [],
                Rows = oe.TryGetProperty("rows", out _) ? [.. Items(oe, "rows").Select(r => new GebeCAD.Core.Production.OrderRow(Int(r, "model"), Int(r, "color"), Many(r)))] : [],
                Fabrics = oe.TryGetProperty("fabrics", out _) ? [.. Items(oe, "fabrics").Select(f => new GebeCAD.Core.Production.OrderFabric(Str(f, "name"), Num(f, "width"))
                {
                    MaxPlies = Whole(f, "maxPlies"), MaxSpreadMm = Maybe(f, "maxSpread"), MaxGarments = Whole(f, "maxGarments"), AnyColor = f.TryGetProperty("anyColor", out _) && Bool(f, "anyColor"),
                })] : [],
            };
            if (order.Problem(doc) is { } error) throw Bad("orden no válida (" + error.TrimEnd('.') + ")");
            doc.SetOrder(order);
        }
    }

    private static void WriteMarker(Utf8JsonWriter w, GebeCAD.Core.Markers.Marker m)
    {
        w.WriteStartObject();
        w.WriteString("fabric", m.Fabric);
        // Desde v31: varias por tejido, y cuántas veces se corta cada una en cada color.
        if (m.Number > 1) w.WriteNumber("number", m.Number);
        if (m.Times.Count > 0)
        {
            w.WriteStartArray("times");
            foreach (var (color, times) in m.Times)
            {
                w.WriteStartObject();
                w.WriteString("color", color);
                w.WriteNumber("count", times);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        w.WriteNumber("width", m.FabricWidthMm);
        w.WriteStartArray("order");
        foreach (var q in m.SizeQuantities) w.WriteNumberValue(q);
        w.WriteEndArray();
        if (m.GuestQuantities.Count > 0)
        {
            w.WriteStartArray("modelOrders");
            foreach (var (model, quantities) in m.GuestQuantities.OrderBy(x => x.Key))
            {
                w.WriteStartObject();
                w.WriteNumber("model", model);
                w.WriteStartArray("order");
                foreach (var q in quantities) w.WriteNumberValue(q);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        w.WriteStartArray("copies");
        foreach (var (piece, count) in m.PieceCopies.OrderBy(kv => kv.Key))
        {
            w.WriteStartObject();
            w.WriteNumber("piece", piece);
            w.WriteNumber("count", count);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("placements");
        foreach (var p in m.Placements)
        {
            w.WriteStartObject();
            w.WriteNumber("piece", p.Instance.PieceId);
            w.WriteNumber("size", p.Instance.SizeIndex);
            w.WriteNumber("copy", p.Instance.Copy);
            w.WriteNumber("x", p.Offset.X);
            w.WriteNumber("y", p.Offset.Y);
            w.WriteBoolean("rotated", p.Rotated180);
            w.WriteBoolean("flipped", p.Flipped);
            if (p.TiltDeg != 0) w.WriteNumber("tilt", p.TiltDeg);
            if (p.Group != 0) w.WriteNumber("group", p.Group);
            if (p.Folded) w.WriteBoolean("folded", true);
            if (p.Instance.Part is { } part) w.WriteNumber("part", part.Second ? 2 : 1);
            if (p.Retouch is { } retouch)
            {
                w.WriteStartArray("retouch");
                foreach (var (name, amount) in retouch.Amounts.OrderBy(a => a.Key, StringComparer.Ordinal))
                {
                    w.WriteStartObject();
                    w.WriteString("alteration", name);
                    w.WriteNumber("value", amount);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
        if (m.Flaws.Count > 0)
        {
            w.WriteStartArray("flaws");
            foreach (var f in m.Flaws)
            {
                w.WriteStartObject();
                w.WriteNumber("x1", f.Min.X);
                w.WriteNumber("y1", f.Min.Y);
                w.WriteNumber("x2", f.Max.X);
                w.WriteNumber("y2", f.Max.Y);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        if (m.Guides.Count > 0)
        {
            w.WriteStartArray("guides");
            foreach (var g in m.Guides)
            {
                w.WriteStartObject();
                w.WriteString("kind", g.Kind.ToString());
                w.WriteNumber("x1", g.From.X);
                w.WriteNumber("y1", g.From.Y);
                w.WriteNumber("x2", g.To.X);
                w.WriteNumber("y2", g.To.Y);
                w.WriteString("text", g.Text);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        if (m.Splits.Count > 0)
        {
            w.WriteStartArray("splits");
            foreach (var (whole, part) in m.Splits.OrderBy(x => (x.Key.PieceId, x.Key.SizeIndex, x.Key.Copy)))
            {
                w.WriteStartObject();
                w.WriteNumber("piece", whole.PieceId);
                w.WriteNumber("size", whole.SizeIndex);
                w.WriteNumber("copy", whole.Copy);
                w.WriteBoolean("across", part.Across);
                w.WriteNumber("at", part.AtMm);
                w.WriteNumber("seam", part.SeamMm);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        if (m.Limits.Count > 0)
        {
            w.WriteStartArray("limits");
            foreach (var (piece, l) in m.Limits.Where(x => !x.Value.IsDefault).OrderBy(x => x.Key))
            {
                w.WriteStartObject();
                w.WriteNumber("piece", piece);
                if (l.HalfTurn is { } turn) w.WriteBoolean("halfTurn", turn);
                if (l.Flip is { } flip) w.WriteBoolean("flip", flip);
                if (l.MaxTiltDeg is { } tilt) w.WriteNumber("maxTilt", tilt);
                if (l.ExtraGapMm != 0) w.WriteNumber("gap", l.ExtraGapMm);
                if (l.Sides is { } sides)
                {
                    w.WriteStartObject("sides");
                    w.WriteNumber("start", sides.Start);
                    w.WriteNumber("end", sides.End);
                    w.WriteNumber("bottom", sides.Bottom);
                    w.WriteNumber("top", sides.Top);
                    w.WriteBoolean("cut", sides.Cut);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        if (m.Settings is { } o)
        {
            w.WriteStartObject("settings");
            w.WriteString("code", o.Code);
            w.WriteNumber("gap", o.GapMm);
            w.WriteNumber("selvedge", o.SelvedgeMm);
            w.WriteString("spread", o.Spread.ToString());
            w.WriteBoolean("doubled", o.Doubled);
            w.WriteString("bundling", o.Bundling.ToString());
            if (o.Pattern != GebeCAD.Core.Markers.FabricPattern.None)
            {
                w.WriteStartObject("pattern");
                w.WriteNumber("stripe", o.Pattern.StripeMm);
                w.WriteNumber("stripeOffset", o.Pattern.StripeOffsetMm);
                w.WriteNumber("plaid", o.Pattern.PlaidMm);
                w.WriteNumber("plaidOffset", o.Pattern.PlaidOffsetMm);
                w.WriteEndObject();
            }
            w.WriteBoolean("rotate180", o.Rotate180Allowed);
            w.WriteBoolean("flip", o.FlipAllowed);
            w.WriteString("category", o.Category);
            if (o.MaxTiltDeg != 0) w.WriteNumber("maxTilt", o.MaxTiltDeg);
            if (o.ShrinkLengthPct != 0) w.WriteNumber("shrinkLength", o.ShrinkLengthPct);
            if (o.ShrinkWidthPct != 0) w.WriteNumber("shrinkWidth", o.ShrinkWidthPct);
            if (o.MaxPlies is { } pl) w.WriteNumber("maxPlies", pl);
            if (o.MaxSpreadMm is { } sp) w.WriteNumber("maxSpread", sp);
            w.WriteEndObject();
        }
        w.WriteEndObject();
    }

    /// <summary>
    /// La única marcada de los proyectos de antes de la 0.42. No decía su tejido, y una pieza sin cantidad escrita era una por prenda, fuera del tejido que
    /// fuera: se escribe, para que la marcada se quede como estaba. Si no se había tocado, no se guarda y sale del modelo.
    /// </summary>
    private static void ReadOldMarker(PatternDocument doc, GebeCAD.Core.Markers.Marker old)
    {
        if (old.Equals(GebeCAD.Core.Markers.Marker.CreateDefault(doc.Sizes))) return;
        if (doc.Model.Fabrics.Count > 0)
        {
            var copies = old.PieceCopies.ToDictionary(kv => kv.Key, kv => kv.Value);
            foreach (var piece in doc.Pieces) copies.TryAdd(piece.Id, 1);
            old = old with { PieceCopies = copies };
        }
        doc.SetMarker(old with { Fabric = GebeCAD.Core.Production.Costing.FabricOfOld(doc, old) });
    }

    private static int[] Quantities(JsonElement e) =>
        [.. Items(e, "order").Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var q) ? q : throw Bad("orden de marcada no válida"))];

    private static IReadOnlyList<GebeCAD.Core.Markers.GuestModel> ReadGuests(JsonElement root)
    {
        var list = new List<GebeCAD.Core.Markers.GuestModel>();
        foreach (var e in Items(root, "models"))
        {
            var fabrics = new Dictionary<string, string>();
            foreach (var f in Items(e, "fabrics"))
                if (!fabrics.TryAdd(Str(f, "name"), Str(f, "here"))) throw Bad("tejido repetido en un modelo añadido");
            var guest = new GebeCAD.Core.Markers.GuestModel(Int(e, "number"), Str(e, "name"), Str(e, "path"), Read(Prop(e, "pattern")), Quantities(e), fabrics) { Variant = e.TryGetProperty("variant", out _) ? Int(e, "variant") : 0 };
            if (guest.Number is < 1 or > GebeCAD.Core.Markers.GuestModel.MaxCount || list.Any(g => g.Number == guest.Number) || guest.Name.Length is 0 or > MaxNameLength || guest.Doc.Guests.Count > 0)
                throw Bad("modelo añadido no válido");
            list.Add(guest);
        }
        return list;
    }

    private static T Named<T>(JsonElement e, string property) where T : struct, Enum =>
        Enum.TryParse<T>(Str(e, property), out var value) && Enum.IsDefined(value) ? value : throw Bad($"{property} no válido");

    private static GebeCAD.Core.Markers.Marker ReadMarker(PatternDocument doc, JsonElement e)
    {
        var order = Quantities(e);
        var others = new Dictionary<int, IReadOnlyList<int>>();
        if (e.TryGetProperty("modelOrders", out _))
            foreach (var o in Items(e, "modelOrders"))
                if (!others.TryAdd(Int(o, "model"), Quantities(o))) throw Bad("prendas de un modelo repetidas");
        var times = new Dictionary<string, int>();
        if (e.TryGetProperty("times", out _))
            foreach (var t in Items(e, "times"))
                if (!times.TryAdd(Str(t, "color"), Int(t, "count"))) throw Bad("color repetido en una marcada");
        var copies = new Dictionary<int, int>();
        foreach (var c in Items(e, "copies"))
            if (!copies.TryAdd(Int(c, "piece"), Int(c, "count"))) throw Bad("piezas por prenda repetidas");
        static GebeCAD.Core.Markers.MarkerInstance Instance(JsonElement x) => new(Int(x, "piece"), Int(x, "size"), Int(x, "copy"));
        var splits = new Dictionary<GebeCAD.Core.Markers.MarkerInstance, GebeCAD.Core.Markers.PiecePart>();
        if (e.TryGetProperty("splits", out _))
            foreach (var x in Items(e, "splits"))
                if (!splits.TryAdd(Instance(x), new GebeCAD.Core.Markers.PiecePart(Bool(x, "across"), Num(x, "at"), Num(x, "seam"), false))) throw Bad("pieza partida dos veces");
        var limits = new Dictionary<int, GebeCAD.Core.Markers.PieceLimits>();
        if (e.TryGetProperty("limits", out _))
            foreach (var l in Items(e, "limits"))
                if (!limits.TryAdd(Int(l, "piece"), new GebeCAD.Core.Markers.PieceLimits
                    {
                        HalfTurn = l.TryGetProperty("halfTurn", out _) ? Bool(l, "halfTurn") : null, Flip = l.TryGetProperty("flip", out _) ? Bool(l, "flip") : null,
                        MaxTiltDeg = l.TryGetProperty("maxTilt", out _) ? Num(l, "maxTilt") : null, ExtraGapMm = l.TryGetProperty("gap", out _) ? Num(l, "gap") : 0,
                        Sides = l.TryGetProperty("sides", out var side) ? new GebeCAD.Core.Markers.SideGaps(Num(side, "start"), Num(side, "end"), Num(side, "bottom"), Num(side, "top"), Bool(side, "cut")) : null,
                    })) throw Bad("permisos de pieza repetidos");
        static GebeCAD.Core.Markers.PieceRetouch? Retouch(JsonElement p)
        {
            if (!p.TryGetProperty("retouch", out _)) return null;
            var amounts = new Dictionary<string, double>();
            foreach (var a in Items(p, "retouch"))
                if (!amounts.TryAdd(Str(a, "alteration"), Num(a, "value"))) throw Bad("arreglo repetido en una pieza de la marcada");
            return new(amounts);
        }
        GebeCAD.Core.Markers.MarkerInstance Placed(JsonElement p)
        {
            var whole = Instance(p);
            if (!p.TryGetProperty("part", out _)) return whole;
            if (!splits.TryGetValue(whole, out var part)) throw Bad("parte de una pieza que no está partida");
            return whole with { Part = part with { Second = Int(p, "part") == 2 } };
        }
        var placements = Items(e, "placements").Select(p => new GebeCAD.Core.Markers.Placement(
            Placed(p),
            new Vec2(Num(p, "x"), Num(p, "y")), Bool(p, "rotated"), Bool(p, "flipped"),
            p.TryGetProperty("tilt", out _) ? Num(p, "tilt") : 0, p.TryGetProperty("group", out _) ? Int(p, "group") : 0) 
        {
            Folded = p.TryGetProperty("folded", out _) && Bool(p, "folded"), Retouch = Retouch(p),
        }).ToArray();
        GebeCAD.Core.Markers.MarkerSettings? settings = null;
        if (e.TryGetProperty("settings", out var s))
            settings = new GebeCAD.Core.Markers.MarkerSettings(Str(s, "code"), Num(s, "gap"), Num(s, "selvedge"),
                s.TryGetProperty("spread", out _) ? Named<GebeCAD.Core.Markers.FabricSpread>(s, "spread") : Bool(s, "tubular") ? GebeCAD.Core.Markers.FabricSpread.Tubular : GebeCAD.Core.Markers.FabricSpread.Open,
                Bool(s, "rotate180"), Bool(s, "flip"), Str(s, "category"),
                s.TryGetProperty("maxPlies", out _) ? Int(s, "maxPlies") : null, s.TryGetProperty("maxSpread", out _) ? Num(s, "maxSpread") : null)
            {
                MaxTiltDeg = s.TryGetProperty("maxTilt", out _) ? Num(s, "maxTilt") : 0,
                ShrinkLengthPct = s.TryGetProperty("shrinkLength", out _) ? Num(s, "shrinkLength") : 0,
                ShrinkWidthPct = s.TryGetProperty("shrinkWidth", out _) ? Num(s, "shrinkWidth") : 0,
                // Antes de la 0.43, un tubular contaba todas las piezas: se queda así.
                Doubled = s.TryGetProperty("doubled", out _) ? Bool(s, "doubled") : !s.TryGetProperty("tubular", out _) || !Bool(s, "tubular"),
                Bundling = s.TryGetProperty("bundling", out _) ? Named<GebeCAD.Core.Markers.Bundling>(s, "bundling") : default,
                Pattern = s.TryGetProperty("pattern", out var pt) ? new GebeCAD.Core.Markers.FabricPattern(Num(pt, "stripe"), Num(pt, "stripeOffset"), Num(pt, "plaid"), Num(pt, "plaidOffset")) : GebeCAD.Core.Markers.FabricPattern.None,
            };
        var marker = new GebeCAD.Core.Markers.Marker(Num(e, "width"), order, copies, placements, settings)
        {
            Fabric = e.TryGetProperty("fabric", out _) ? Str(e, "fabric") : "",
            Number = e.TryGetProperty("number", out _) ? Int(e, "number") : 1,
            Times = times,
            GuestQuantities = others,
            Splits = splits,
            Limits = limits,
            Flaws = e.TryGetProperty("flaws", out _) ? Items(e, "flaws").Select(f => new GebeCAD.Core.Markers.FabricFlaw(new Vec2(Num(f, "x1"), Num(f, "y1")), new Vec2(Num(f, "x2"), Num(f, "y2")))).ToArray() : [],
            Guides = e.TryGetProperty("guides", out _) ? Items(e, "guides").Select(g => new GebeCAD.Core.Markers.MarkerGuide(Named<GebeCAD.Core.Markers.GuideKind>(g, "kind"), new Vec2(Num(g, "x1"), Num(g, "y1")), new Vec2(Num(g, "x2"), Num(g, "y2")), Str(g, "text"))).ToArray() : [],
        };
        if (marker.Validate() is { } why) throw Bad("marcada no válida (" + why.TrimEnd('.') + ")");
        return marker;
    }

    private static SizeTable ReadSizes(JsonElement e)
    {
        var names = Items(e, "names").Select(n => n.ValueKind == JsonValueKind.String ? n.GetString()! : throw Bad("nombre de talla no válido")).ToArray();
        var baseIndex = Int(e, "base");
        if (SizeTable.Validate(names, baseIndex) is not null) throw Bad("tabla de tallas no válida");
        return new SizeTable(names, baseIndex);
    }

    private static Vec2[] ReadGrade(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() > SizeTable.MaxSizes) throw Bad("regla de escalado no válida");
        return e.EnumerateArray().Select(step =>
        {
            if (step.ValueKind != JsonValueKind.Array || step.GetArrayLength() != 2) throw Bad("regla de escalado no válida");
            var xy = step.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d)
                ? d : throw Bad("regla de escalado no válida")).ToArray();
            return new Vec2(xy[0], xy[1]);
        }).ToArray();
    }

    private static PieceEntity ReadPiece(PatternDocument doc, JsonElement e)
    {
        var name = Str(e, "name");
        if (PieceEntity.ValidateName(name) is not null) throw Bad("nombre de pieza no válido");
        var edges = Items(e, "edges").Select(x => new PieceEdge(Int(x, "line"), Bool(x, "reversed"))).ToArray();
        var seams = Items(e, "seams").Select(x => x.ValueKind == JsonValueKind.Number && x.TryGetDouble(out var d) && PieceEntity.ValidateSeam(d) is null
            ? d : throw Bad("margen de costura no válido")).ToArray();
        if (edges.Length == 0 || seams.Length != edges.Length) throw Bad("la pieza no tiene un margen por tramo");
        if (edges.Select(x => x.LineId).Distinct().Count() != edges.Length) throw Bad("una pieza repite una línea");
        if (edges.Any(x => doc.FindLine(x.LineId) is null)) throw Bad("una pieza usa una línea que no existe");
        for (var i = 0; i < edges.Length; i++)
        {
            var a = doc.FindLine(edges[i].LineId)!;
            var b = doc.FindLine(edges[(i + 1) % edges.Length].LineId)!;
            var aEnd = edges[i].Reversed ? a.StartPointId : a.EndPointId;
            var bStart = edges[(i + 1) % edges.Length].Reversed ? b.EndPointId : b.StartPointId;
            if (aEnd != bStart) throw Bad("el contorno de una pieza no está cerrado");
        }
        var notches = Items(e, "notches").Select(x => new Notch(Int(x, "line"), Num(x, "along"),
            x.TryGetProperty("bisector", out _) && Bool(x, "bisector"),
            x.TryGetProperty("type", out _) ? Int(x, "type") : 1,
            x.TryGetProperty("angle", out _) ? Num(x, "angle") : 0,
            x.TryGetProperty("cross", out _) ? Int(x, "cross") : 0,
            x.TryGetProperty("grade", out _) ? new NotchGrade(Bool(x, "gradeFromEnd"), [.. Items(x, "grade").Select(v =>
                v.ValueKind == JsonValueKind.Number && v.GetDouble() is var step && Math.Abs(step) <= PointEntity.MaxGradeStepMm ? step : throw Bad("escalado de piquete no válido"))]) : null)).ToArray();
        if (notches.Any(n => n.Type < 1 || n.Type > doc.NotchTypes.Count || Math.Abs(n.AngleDeg) > 80 || (n.CrossLineId != 0 && doc.FindLine(n.CrossLineId) is null)))
            throw Bad("piquete no válido");
        if (notches.Any(n => !edges.Any(x => x.LineId == n.LineId) || n.AlongMm < 0)) throw Bad("piquete fuera del contorno");
        var g = Prop(e, "grain");
        var internals = e.TryGetProperty("internals", out _)
            ? Items(e, "internals").Select(x => new InternalLine(Int(x, "line"), Bool(x, "fold"))).ToArray()
            : [];
        if (internals.Any(i => doc.FindLine(i.LineId) is null || edges.Any(x => x.LineId == i.LineId))
            || internals.Select(i => i.LineId).Distinct().Count() != internals.Length)
            throw Bad("línea interna de pieza no válida");
        var drills = e.TryGetProperty("drills", out _)
            ? Items(e, "drills").Select(x => new Drill(new Vec2(Num(x, "x"), Num(x, "y")), Num(x, "diameter"),
                x.TryGetProperty("grade", out var dg) ? ReadGrade(dg) : null) { OneSide = x.TryGetProperty("oneSide", out _) && Bool(x, "oneSide") }).ToArray()
            : [];
        if (drills.Any(d => !d.Position.IsWithinLimits || PieceEntity.ValidateDrill(d.DiameterMm) is not null
            || PointEntity.ValidateGrade(d.Grade, doc.Sizes) is not null)) throw Bad("taladro no válido");
        var annotations = e.TryGetProperty("annotations", out _)
            ? Items(e, "annotations").Select(x => new Annotation(new Vec2(Num(x, "x"), Num(x, "y")), Str(x, "text"), Num(x, "height"), Num(x, "angle"))).ToArray()
            : [];
        if (annotations.Any(a => !a.Position.IsWithinLimits || PieceEntity.ValidateAnnotation(a.Text, a.HeightMm) is not null))
            throw Bad("anotación no válida");
        // Pinzas (v9). Una marca que ya no encaja con el contorno se descarta: el archivo abre igual.
        var darts = e.TryGetProperty("darts", out _)
            ? Items(e, "darts").Select(x => new Dart(Int(x, "apex"), Int(x, "legA"), Int(x, "legB"), Str(x, "press") switch
            {
                "a" => DartPress.TowardA,
                "b" => DartPress.TowardB,
                _ => throw Bad("pinza no válida"),
            })).Where(d => doc.FindPoint(d.ApexPointId) is not null).ToArray()
            : [];
        var piece = new PieceEntity(Id(e), name.Trim(), edges, seams, notches, new Vec2(Num(g, "x1"), Num(g, "y1")), new Vec2(Num(g, "x2"), Num(g, "y2")), internals,
            drills, annotations, darts, ReadPleats(e), null);
        // Fruncidos (v9): uno que ya no está en el contorno se descarta.
        var gathers = e.TryGetProperty("gathers", out _)
            ? Items(e, "gathers").Select(x => new Gather(Int(x, "start"), Int(x, "end"), Num(x, "final"),
                x.TryGetProperty("target", out _) ? Int(x, "target") : null,
                Items(x, "basting").Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var id) ? id : throw Bad("fruncido no válido")).ToArray()))
                .ToArray()
            : [];
        if (gathers.Any(g => !double.IsFinite(g.FinalMm) || g.FinalMm <= 0)) throw Bad("fruncido no válido");
        piece = piece.WithGathers(gathers.Where(g => doc.GatherFits(piece, g)).ToArray());
        return ReadStyle(doc, e, piece);
    }

    private static void WriteStyle(Utf8JsonWriter w, PatternDocument doc, PieceEntity piece)
    {
        var s = piece.Style;
        var corners = s.Corners.Where(c => doc.CornerIndex(piece, c.PointId) >= 0).ToArray();
        var tapers = s.Tapers.Where(t => piece.UsesLine(t.LineId)).ToArray();
        if (s.CornersOff) w.WriteBoolean("cornersOff", true);
        if (s.Hidden) w.WriteBoolean("seamHidden", true);
        // Desde v29: pieza simétrica (de la que se guarda media) y las líneas que van solo en esa mitad.
        if (piece.MirrorLineId != 0)
        {
            w.WriteNumber("mirror", piece.MirrorLineId);
            w.WriteStartArray("oneSide");
            foreach (var id in s.OneSide.Where(piece.UsesInternal)) w.WriteNumberValue(id);
            w.WriteEndArray();
        }
        // Desde v32: margen de los huecos de dentro.
        if (s.HoleSeams.Where(h => piece.UsesInternal(h.LineId)).ToArray() is { Length: > 0 } holeSeams)
        {
            w.WriteStartArray("holeSeams");
            foreach (var h in holeSeams)
            {
                w.WriteStartObject();
                w.WriteNumber("line", h.LineId);
                w.WriteNumber("seam", h.SeamMm);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        // Desde v32: textos que siguen una línea.
        if (s.LineTexts.Where(t => piece.UsesLine(t.LineId) || piece.UsesInternal(t.LineId)).ToArray() is { Length: > 0 } lineTexts)
        {
            w.WriteStartArray("lineTexts");
            foreach (var t in lineTexts)
            {
                w.WriteStartObject();
                w.WriteNumber("line", t.LineId);
                w.WriteString("text", t.Text);
                w.WriteNumber("height", t.HeightMm);
                w.WriteNumber("at", t.At);
                if (t.OtherSide) w.WriteBoolean("otherSide", true);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        if (corners.Length > 0)
        {
            w.WriteStartArray("corners");
            foreach (var c in corners)
            {
                w.WriteStartObject();
                w.WriteNumber("point", c.PointId);
                w.WriteString("kind", c.Kind.ToString());
                w.WriteNumber("size", c.SizeMm);
                w.WriteNumber("size2", c.Size2Mm);
                w.WriteNumber("line", c.LineId);
                w.WriteString("notch", c.Notch.ToString());
                w.WriteNumber("type", c.NotchType);
                if (c.IsMatch)
                {
                    w.WriteNumber("matchPiece", c.MatchPieceId);
                    w.WriteNumber("matchPoint", c.MatchPointId);
                    w.WriteNumber("matchLine", c.MatchLineId);
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        if (tapers.Length == 0) return;
        w.WriteStartArray("tapers");
        foreach (var t in tapers)
        {
            w.WriteStartObject();
            w.WriteNumber("line", t.LineId);
            w.WriteNumber("start", t.StartMm);
            w.WriteNumber("end", t.EndMm);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    /// <summary>Esquinas y cuñas del margen (v16). Una esquina que ya no está en el contorno se descarta.</summary>
    private static PieceEntity ReadStyle(PatternDocument doc, JsonElement e, PieceEntity piece)
    {
        bool Flag(string name) => e.TryGetProperty(name, out _) && Bool(e, name);
        T Kind<T>(JsonElement x, string name) where T : struct, Enum => Enum.TryParse<T>(Str(x, name), out var v) && Enum.IsDefined(v) ? v : throw Bad("esquina del margen no válida");
        int Match(JsonElement x, string name) => x.TryGetProperty(name, out _) ? Int(x, name) : 0;
        var corners = e.TryGetProperty("corners", out _)
            ? Items(e, "corners").Select(x => new SeamCorner(Int(x, "point"), Kind<CornerKind>(x, "kind"), Num(x, "size"), Num(x, "size2"), Int(x, "line"), Kind<CornerNotch>(x, "notch"), Int(x, "type"),
                Match(x, "matchPiece"), Match(x, "matchPoint"), Match(x, "matchLine"))).ToArray()
            : [];
        if (corners.Any(c => !(c.SizeMm is >= 0 and <= PieceEntity.MaxSeamMm) || !(c.Size2Mm is >= 0 and <= PieceEntity.MaxSeamMm) || c.NotchType < 1 || c.NotchType > doc.NotchTypes.Count))
            throw Bad("esquina del margen no válida");
        var tapers = e.TryGetProperty("tapers", out _)
            ? Items(e, "tapers").Select(x => new SeamTaper(Int(x, "line"), Num(x, "start"), Num(x, "end"))).ToArray() : [];
        if (tapers.Any(t => (PieceEntity.ValidateSeam(t.StartMm) ?? PieceEntity.ValidateSeam(t.EndMm)) is not null)) throw Bad("margen en cuña no válido");
        HoleSeam[] holeSeams = e.TryGetProperty("holeSeams", out _)
            ? [.. Items(e, "holeSeams").Select(x => new HoleSeam(Int(x, "line"), Num(x, "seam"))).Where(h => piece.UsesInternal(h.LineId))] : [];
        if (holeSeams.Any(h => PieceEntity.ValidateSeam(h.SeamMm) is not null)) throw Bad("margen de un hueco no válido");
        LineText[] lineTexts = e.TryGetProperty("lineTexts", out _)
            ? [.. Items(e, "lineTexts").Select(x => new LineText(Int(x, "line"), Str(x, "text"), Num(x, "height"), Num(x, "at"), x.TryGetProperty("otherSide", out _) && Bool(x, "otherSide")))
                .Where(t => piece.UsesLine(t.LineId) || piece.UsesInternal(t.LineId))] : [];
        if (lineTexts.Any(t => PieceEntity.ValidateAnnotation(t.Text, t.HeightMm) is not null || !(t.At is >= 0 and <= 1))) throw Bad("texto de una línea no válido");
        var style = new SeamStyle(corners.Where(c => doc.CornerIndex(piece, c.PointId) >= 0).ToArray(), tapers.Where(t => piece.UsesLine(t.LineId)).ToArray(), Flag("cornersOff"), Flag("seamHidden"))
        {
            MirrorLineId = Match(e, "mirror"),
            HoleSeams = holeSeams,
            LineTexts = lineTexts,
            OneSide = e.TryGetProperty("oneSide", out _) ? [.. Items(e, "oneSide").Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : throw Bad("número no válido")).Where(piece.UsesInternal)] : [],
        };
        if (style.MirrorLineId != 0 && !piece.UsesLine(style.MirrorLineId)) throw Bad("el lomo de una pieza simétrica no es de su contorno");
        return style.Equals(SeamStyle.None) ? piece : piece.WithStyle(style);
    }

    private static Pleat[] ReadPleats(JsonElement e) =>
        e.TryGetProperty("pleats", out _)
            ? Items(e, "pleats").Select(x => new Pleat(
                Str(x, "kind") switch { "knife" => PleatKind.Knife, "box" => PleatKind.Box, "inverted" => PleatKind.Inverted, _ => throw Bad("pliegue no válido") },
                Str(x, "reach") switch { "edge" => PleatReach.EdgeToEdge, "point" => PleatReach.ToPoint, "sewn" => PleatReach.Sewn, "floating" => PleatReach.Floating, _ => throw Bad("pliegue no válido") },
                Num(x, "depth"),
                x.TryGetProperty("depthEnd", out _) ? Num(x, "depthEnd") : null,
                x.TryGetProperty("sewn", out _) ? Num(x, "sewn") : null,
                Str(x, "side") switch { "fixed" => PleatSide.TowardFixed, "moved" => PleatSide.TowardMoved, _ => throw Bad("pliegue no válido") },
                Items(x, "lines").Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var id) ? id : throw Bad("pliegue no válido")).ToArray()))
                .ToArray()
            : [];

    private static JsonElement.ArrayEnumerator Items(JsonElement e, string name)
    {
        var arr = Prop(e, name);
        if (arr.ValueKind != JsonValueKind.Array) throw Bad($"«{name}» no es una lista");
        if (arr.GetArrayLength() > MaxPieceItems) throw Bad($"«{name}» tiene demasiados elementos");
        return arr.EnumerateArray();
    }

    private static bool Bool(JsonElement e, string name) => Prop(e, name).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Bad($"«{name}» no es verdadero/falso"),
    };

    private static LineKind Kind(JsonElement e) => Str(e, "kind") switch
    {
        "straight" => LineKind.Straight,
        "curve" => LineKind.Curve,
        _ => throw Bad("tipo de línea desconocido"),
    };

    private static LineEntity ReadLine(JsonElement e, int version)
    {
        var points = LinePoints(e);
        var kind = Kind(e);
        if (version < 6 || !e.TryGetProperty("corners", out var c)) return new LineEntity(Id(e), points, kind);
        if (c.ValueKind != JsonValueKind.Array) throw Bad("esquina de línea no válida");
        var corners = c.EnumerateArray()
            .Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) && i >= 1 && i <= points.Length - 2
                ? i : throw Bad("esquina de línea no válida"))
            .ToArray();
        return new LineEntity(Id(e), points, kind, corners);
    }

    private static int[] LinePoints(JsonElement e)
    {
        var arr = Prop(e, "points");
        if (arr.ValueKind != JsonValueKind.Array) throw Bad("«points» no es una lista");
        if (arr.GetArrayLength() > MaxLinePoints) throw Bad("línea con demasiados puntos");
        return arr.EnumerateArray()
            .Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) && i > 0 ? i : throw Bad("punto de línea no válido"))
            .ToArray();
    }

    private static GbcFormatException Bad(string detail) => new($"El archivo no es válido: {detail}.");

    private static JsonElement Prop(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : throw Bad($"falta «{name}»");

    private static int Int(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out var i) ? i : throw Bad($"«{name}» no es un entero");

    private static int Id(JsonElement e) => Int(e, "id") is var id and > 0 ? id : throw Bad("identificador no válido");

    private static double? Maybe(JsonElement e, string name) => e.TryGetProperty(name, out _) ? Num(e, name) : null;

    private static double Num(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetDouble(out var d) && double.IsFinite(d) && Math.Abs(d) <= Vec2.MaxAbsCoordinate
            ? d : throw Bad($"«{name}» no es un número válido");

    private static string Str(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString()! : throw Bad($"«{name}» no es texto");

    private static JsonElement.ArrayEnumerator Arr(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.Array } v ? v.EnumerateArray() : throw Bad($"«{name}» no es una lista");
}

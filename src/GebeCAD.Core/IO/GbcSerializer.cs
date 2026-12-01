using System.Text;
using System.Text.Json;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.IO;

/// <summary>Formato nativo .gbc: JSON UTF-8 versionado. Todo archivo se valida entero antes de usarlo.</summary>
public static class GbcSerializer
{
    public const int FormatVersion = 2;
    private const int MaxLinePoints = 10_000;
    public const long MaxBytes = 50L * 1024 * 1024;
    private const int MaxNameLength = 200;

    public static string Serialize(PatternDocument doc)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("formatVersion", FormatVersion);
            w.WriteString("units", "mm");
            w.WriteNumber("nextId", doc.NextId);
            w.WriteStartArray("points");
            foreach (var p in doc.Points)
            {
                w.WriteStartObject();
                w.WriteNumber("id", p.Id);
                w.WriteString("name", p.Name);
                w.WriteNumber("x", p.Position.X);
                w.WriteNumber("y", p.Position.Y);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("lines");
            foreach (var l in doc.Lines)
            {
                w.WriteStartObject();
                w.WriteNumber("id", l.Id);
                w.WriteString("kind", l.Kind == LineKind.Curve ? "curve" : "straight");
                w.WriteStartArray("points");
                foreach (var id in l.PointIds) w.WriteNumberValue(id);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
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
            using var jd = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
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
        foreach (var e in Arr(root, "points"))
        {
            var pos = new Vec2(Num(e, "x"), Num(e, "y"));
            var name = Str(e, "name");
            if (name.Length > MaxNameLength) throw Bad("nombre de punto demasiado largo");
            doc.InsertPoint(new PointEntity(Id(e), name, pos));
        }
        foreach (var e in Arr(root, "lines"))
        {
            var line = version == 1
                ? new LineEntity(Id(e), Int(e, "start"), Int(e, "end"))
                : new LineEntity(Id(e), LinePoints(e), Kind(e));
            if (LineEntity.ValidatePointCount(line.Kind, line.PointIds.Count) is { } error) throw Bad(error.TrimEnd('.').ToLowerInvariant());
            if (line.PointIds.Any(id => doc.FindPoint(id) is null)) throw Bad("una línea usa un punto que no existe");
            for (var i = 1; i < line.PointIds.Count; i++)
                if (line.PointIds[i] == line.PointIds[i - 1]) throw Bad("una línea repite un punto seguido");
            if (line.Kind == LineKind.Straight && doc.Lines.Any(l => l.Connects(line.StartPointId, line.EndPointId))) throw Bad("línea repetida");
            doc.InsertLine(line);
        }

        var maxId = doc.Points.Select(p => p.Id).Concat(doc.Lines.Select(l => l.Id)).DefaultIfEmpty(0).Max();
        var nextId = Int(root, "nextId");
        if (nextId <= maxId) throw Bad("contador de identificadores incoherente");
        doc.NextId = nextId;
        return doc;
    }

    private static LineKind Kind(JsonElement e) => Str(e, "kind") switch
    {
        "straight" => LineKind.Straight,
        "curve" => LineKind.Curve,
        _ => throw Bad("tipo de línea desconocido"),
    };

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

    private static double Num(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetDouble(out var d) && double.IsFinite(d) && Math.Abs(d) <= Vec2.MaxAbsCoordinate
            ? d : throw Bad($"«{name}» no es un número válido");

    private static string Str(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString()! : throw Bad($"«{name}» no es texto");

    private static JsonElement.ArrayEnumerator Arr(JsonElement e, string name) =>
        Prop(e, name) is { ValueKind: JsonValueKind.Array } v ? v.EnumerateArray() : throw Bad($"«{name}» no es una lista");
}

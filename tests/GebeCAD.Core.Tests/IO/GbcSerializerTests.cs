using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.IO;

public sealed class GbcSerializerTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("gbc").FullName;

    public void Dispose() => Directory.Delete(dir, true);

    private static PatternDocument Sample()
    {
        var doc = new PatternDocument();
        var s = new UndoStack(doc);
        var a = new AddPointCommand(new Vec2(0, 0)); s.Execute(a);
        var b = new AddPointCommand(new Vec2(123.456789012345, -0.1), "Cintura"); s.Execute(b);
        s.Execute(new AddLineCommand(a.CreatedId, b.CreatedId));
        return doc;
    }

    private const string Valid = """
        { "formatVersion": 1, "units": "mm", "nextId": 4,
          "points": [ { "id": 1, "name": "P1", "x": 0.0, "y": 0.0 },
                      { "id": 2, "name": "P2", "x": 10.5, "y": 20 } ],
          "lines":  [ { "id": 3, "start": 1, "end": 2 } ] }
        """;

    [Fact]
    public void Deserialize_ValidSample()
    {
        var doc = GbcSerializer.Deserialize(Valid);
        Assert.Equal(2, doc.Points.Count);
        Assert.Equal(new Vec2(10.5, 20), doc.FindPoint(2)!.Position);
        Assert.Equal(4, doc.NextId);
    }

    [Fact]
    public void RoundTrip_PreservesEverything()
    {
        var original = Sample();
        var copy = GbcSerializer.Deserialize(GbcSerializer.Serialize(original));
        Assert.Equal(original.NextId, copy.NextId);
        Assert.Equal(original.Points.Select(p => (p.Id, p.Name, p.Position)), copy.Points.Select(p => (p.Id, p.Name, p.Position)));
        Assert.Equal(original.Lines, copy.Lines);
    }

    [Theory]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 4, "points": [ """)]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": [ { "id": 1, "name": "P1", "x": "NaN", "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": [ { "id": 1, "name": "P1", "x": 1e400, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": [ { "id": 1, "name": "P1", "x": 1e300, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 3, "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0 }, { "id": 1, "name": "P2", "x": 1, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 4, "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0 } ], "lines": [ { "id": 3, "start": 1, "end": 2 } ] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 4, "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0 } ], "lines": [ { "id": 3, "start": 1, "end": 1 } ] }""")]
    [InlineData("""{ "formatVersion": 2, "units": "mm", "nextId": 1, "points": [], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "in", "nextId": 1, "points": [], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 1, "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": [ { "id": 0, "name": "P1", "x": 0, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": [ { "id": 1, "x": 0, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": {}, "lines": [] }""")]
    public void Deserialize_Invalid_Throws(string json) =>
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(json));

    [Fact]
    public void FutureVersion_MessageMentionsNewerVersion()
    {
        var ex = Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize("""{ "formatVersion": 2, "units": "mm", "nextId": 1, "points": [], "lines": [] }"""));
        Assert.Contains("más reciente", ex.Message);
    }

    [Fact]
    public void Load_TooLarge_Throws()
    {
        var path = Path.Combine(dir, "big.gbc");
        using (var fs = File.Create(path)) fs.SetLength(GbcSerializer.MaxBytes + 1);
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Load(path));
    }

    [Fact]
    public void SaveThenLoad_RoundTrip()
    {
        var path = Path.Combine(dir, "a.gbc");
        GbcSerializer.Save(Sample(), path);
        Assert.Equal(3, GbcSerializer.Load(path).Points.Count + GbcSerializer.Load(path).Lines.Count);
    }

    [Fact]
    public void Save_CreatesBak()
    {
        var path = Path.Combine(dir, "a.gbc");
        File.WriteAllText(path, Valid);
        GbcSerializer.Save(Sample(), path);
        Assert.Equal(Valid, File.ReadAllText(path + ".bak"));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Save_WhenWriteFails_OriginalUntouched()
    {
        var path = Path.Combine(dir, "a.gbc");
        File.WriteAllText(path, Valid);
        Directory.CreateDirectory(path + ".tmp"); // impide crear el temporal
        Assert.ThrowsAny<Exception>(() => GbcSerializer.Save(Sample(), path));
        Assert.Equal(Valid, File.ReadAllText(path));
    }
}

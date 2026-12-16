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
    [InlineData("""{ "formatVersion": 6, "units": "mm", "nextId": 1, "points": [], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "in", "nextId": 1, "points": [], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 1, "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": [ { "id": 0, "name": "P1", "x": 0, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": [ { "id": 1, "x": 0, "y": 0 } ], "lines": [] }""")]
    [InlineData("""{ "formatVersion": 1, "units": "mm", "nextId": 2, "points": {}, "lines": [] }""")]
    public void Deserialize_Invalid_Throws(string json) =>
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(json));

    private const string P3 = """ "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0 }, { "id": 2, "name": "P2", "x": 50, "y": 20 }, { "id": 3, "name": "P3", "x": 100, "y": 0 } ], """;

    [Fact]
    public void RoundTrip_WithCurve()
    {
        var doc = new PatternDocument();
        var s = new UndoStack(doc);
        s.Execute(new AddGeometryCommand([new(0, 0), new(50, 20), new(100, 0)],
            [(LineKind.Curve, [VertexRef.New(0), VertexRef.New(1), VertexRef.New(2)]), (LineKind.Straight, [VertexRef.New(0), VertexRef.New(2)])], "x"));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Lines, back.Lines);
        Assert.Equal(doc.LineLength(doc.Lines[0]), back.LineLength(back.Lines[0]), 12);
        Assert.Contains($"\"formatVersion\": {GbcSerializer.FormatVersion}", GbcSerializer.Serialize(doc));
    }

    [Fact]
    public void Deserialize_V1_StillOpens()
    {
        var doc = GbcSerializer.Deserialize(Valid);
        var line = Assert.Single(doc.Lines);
        Assert.Equal(LineKind.Straight, line.Kind);
        Assert.Equal([1, 2], line.PointIds);
    }

    [Theory]
    [InlineData("""{ "formatVersion": 2, "units": "mm", "nextId": 5,""" + P3 + """ "lines": [ { "id": 4, "kind": "curve", "points": [1, 2, 9] } ] }""")]
    [InlineData("""{ "formatVersion": 2, "units": "mm", "nextId": 5,""" + P3 + """ "lines": [ { "id": 4, "kind": "curve", "points": [1, 2] } ] }""")]
    [InlineData("""{ "formatVersion": 2, "units": "mm", "nextId": 5,""" + P3 + """ "lines": [ { "id": 4, "kind": "straight", "points": [1, 2, 3] } ] }""")]
    [InlineData("""{ "formatVersion": 2, "units": "mm", "nextId": 5,""" + P3 + """ "lines": [ { "id": 4, "kind": "spiral", "points": [1, 2, 3] } ] }""")]
    [InlineData("""{ "formatVersion": 2, "units": "mm", "nextId": 5,""" + P3 + """ "lines": [ { "id": 4, "kind": "curve", "points": [1, 1, 3] } ] }""")]
    [InlineData("""{ "formatVersion": 2, "units": "mm", "nextId": 5,""" + P3 + """ "lines": [ { "id": 4, "kind": "curve", "points": "1,2,3" } ] }""")]
    [InlineData("""{ "formatVersion": 2, "units": "mm", "nextId": 5,""" + P3 + """ "lines": [ { "id": 4, "start": 1, "end": 2 } ] }""")]
    public void Deserialize_V2_Invalid_Throws(string json) =>
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(json));

    [Fact]
    public void Deserialize_V2_Curve()
    {
        var doc = GbcSerializer.Deserialize("""{ "formatVersion": 2, "units": "mm", "nextId": 5,""" + P3 + """ "lines": [ { "id": 4, "kind": "curve", "points": [1, 2, 3] } ] }""");
        Assert.Equal(LineKind.Curve, Assert.Single(doc.Lines).Kind);
    }

    private const string Rect = """ "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0 }, { "id": 2, "name": "P2", "x": 100, "y": 0 }, { "id": 3, "name": "P3", "x": 100, "y": 100 } ], "lines": [ { "id": 4, "kind": "straight", "points": [1, 2] }, { "id": 5, "kind": "straight", "points": [2, 3] }, { "id": 6, "kind": "straight", "points": [3, 1] } ], """;

    private static string V3(string pieces) => """{ "formatVersion": 3, "units": "mm", "nextId": 8,""" + Rect + pieces + " }";

    private const string GoodPiece = """ "pieces": [ { "id": 7, "name": "Delantero", "edges": [ { "line": 4, "reversed": false }, { "line": 5, "reversed": false }, { "line": 6, "reversed": false } ], "seams": [10, 10, 15], "notches": [ { "line": 4, "along": 30 } ], "grain": { "x1": 50, "y1": 10, "x2": 50, "y2": 60 } } ] """;

    [Fact]
    public void RoundTrip_WithPiece()
    {
        var doc = GbcSerializer.Deserialize(V3(GoodPiece));
        var piece = Assert.Single(doc.Pieces);
        Assert.Equal("Delantero", piece.Name);
        Assert.Equal(15, piece.SeamMm[2], 9);
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(piece, Assert.Single(back.Pieces));
    }

    [Fact]
    public void V2_StillOpens_WithoutPieces()
    {
        var doc = GbcSerializer.Deserialize("""{ "formatVersion": 2, "units": "mm", "nextId": 7,""" + Rect.TrimEnd().TrimEnd(',') + " }");
        Assert.Empty(doc.Pieces);
        Assert.Equal(3, doc.Lines.Count);
    }

    [Theory]
    [InlineData(""" "pieces": [ { "id": 7, "name": "A", "edges": [ { "line": 4, "reversed": false }, { "line": 5, "reversed": false } ], "seams": [10, 10], "notches": [], "grain": { "x1": 0, "y1": 0, "x2": 0, "y2": 10 } } ] """)]
    [InlineData(""" "pieces": [ { "id": 7, "name": "A", "edges": [ { "line": 4, "reversed": false }, { "line": 5, "reversed": false }, { "line": 6, "reversed": false } ], "seams": [10, 10], "notches": [], "grain": { "x1": 0, "y1": 0, "x2": 0, "y2": 10 } } ] """)]
    [InlineData(""" "pieces": [ { "id": 7, "name": "A", "edges": [ { "line": 4, "reversed": false }, { "line": 5, "reversed": false }, { "line": 6, "reversed": false } ], "seams": [10, -1, 10], "notches": [], "grain": { "x1": 0, "y1": 0, "x2": 0, "y2": 10 } } ] """)]
    [InlineData(""" "pieces": [ { "id": 7, "name": "A", "edges": [ { "line": 4, "reversed": false }, { "line": 5, "reversed": false }, { "line": 6, "reversed": false } ], "seams": [10, 10, 10], "notches": [ { "line": 99, "along": 3 } ], "grain": { "x1": 0, "y1": 0, "x2": 0, "y2": 10 } } ] """)]
    [InlineData(""" "pieces": [ { "id": 7, "name": "A", "edges": [ { "line": 4, "reversed": true }, { "line": 5, "reversed": false }, { "line": 6, "reversed": false } ], "seams": [10, 10, 10], "notches": [], "grain": { "x1": 0, "y1": 0, "x2": 0, "y2": 10 } } ] """)]
    [InlineData(""" "pieces": [ { "id": 7, "name": "", "edges": [ { "line": 4, "reversed": false }, { "line": 5, "reversed": false }, { "line": 6, "reversed": false } ], "seams": [10, 10, 10], "notches": [], "grain": { "x1": 0, "y1": 0, "x2": 0, "y2": 10 } } ] """)]
    [InlineData(""" "pieces": [ { "id": 7, "name": "A", "edges": [ { "line": 4, "reversed": false }, { "line": 5, "reversed": false }, { "line": 6, "reversed": false } ], "seams": [10, 10, 10], "notches": [], "grain": { "x1": 0, "y1": 0, "x2": "x", "y2": 10 } } ] """)]
    public void Piece_Invalid_Throws(string pieces) =>
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(V3(pieces)));

    private const string V4Points = """ "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0, "grade": [[1, 0], [2, 0]] }, { "id": 2, "name": "P2", "x": 10, "y": 0 } ], "lines": [], "pieces": [] """;

    private static string V4(string sizes, string points = V4Points) =>
        """{ "formatVersion": 4, "units": "mm", "nextId": 3, """ + sizes + "," + points + " }";

    [Fact]
    public void RoundTrip_SizesAndGrades()
    {
        var doc = GbcSerializer.Deserialize(V4(""" "sizes": { "names": ["S", "M", "L"], "base": 1 } """));
        Assert.Equal(["S", "M", "L"], doc.Sizes.Names);
        Assert.Equal(1, doc.Sizes.BaseIndex);
        Assert.Equal([new Vec2(1, 0), new Vec2(2, 0)], doc.FindPoint(1)!.Grade);
        Assert.Null(doc.FindPoint(2)!.Grade);
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Sizes, back.Sizes);
        Assert.Equal(doc.FindPoint(1)!.Grade, back.FindPoint(1)!.Grade);
    }

    [Fact]
    public void V3_OpensWithDefaultSizes()
    {
        var doc = GbcSerializer.Deserialize(Valid);
        Assert.Equal(SizeTable.Default, doc.Sizes);
    }

    [Theory]
    [InlineData(""" "sizes": { "names": ["S", "M"], "base": 0 } """)]
    [InlineData(""" "sizes": { "names": ["S", "S", "L"], "base": 0 } """)]
    [InlineData(""" "sizes": { "names": ["S", "M", "L"], "base": 3 } """)]
    [InlineData(""" "sizes": { "names": [], "base": 0 } """)]
    [InlineData(""" "sizes": { "names": ["S", 5, "L"], "base": 0 } """)]
    public void Sizes_Or_Grades_Invalid_Throws(string sizes) =>
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(V4(sizes)));

    [Fact]
    public void Grade_NotANumber_Throws() =>
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(V4(""" "sizes": { "names": ["S", "M", "L"], "base": 1 } """,
            """ "points": [ { "id": 1, "name": "P1", "x": 0, "y": 0, "grade": [[1, "a"], [2, 0]] } ], "lines": [], "pieces": [] """)));

    [Fact]
    public void FutureVersion_MessageMentionsNewerVersion()
    {
        var ex = Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize("""{ "formatVersion": 99, "units": "mm", "nextId": 1, "points": [], "lines": [] }"""));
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

    [Fact]
    public void Guarda_y_lee_esquinas()
    {
        var doc = new PatternDocument();
        new UndoStack(doc).Execute(AddGeometryCommand.WithCorners([new(0, 0), new(50, 30), new(100, 0), new(150, 40)],
            [(LineKind.Curve, [VertexRef.New(0), VertexRef.New(1), VertexRef.New(2), VertexRef.New(3)], [2])], "x"));
        var json = GbcSerializer.Serialize(doc);
        Assert.Contains("\"corners\"", json);
        var back = GbcSerializer.Deserialize(json);
        Assert.Equal(doc.Lines, back.Lines);
        Assert.True(back.Lines[0].IsCorner(2));
    }

    [Fact]
    public void Sin_esquinas_no_se_escribe_corners() =>
        Assert.DoesNotContain("corners", GbcSerializer.Serialize(Sample()));

    private static string Curve4Json(int version, string? corners)
    {
        var doc = new PatternDocument();
        new UndoStack(doc).Execute(new AddGeometryCommand([new(0, 0), new(50, 30), new(100, 0), new(150, 40)],
            [(LineKind.Curve, [VertexRef.New(0), VertexRef.New(1), VertexRef.New(2), VertexRef.New(3)])], "x"));
        var node = System.Text.Json.Nodes.JsonNode.Parse(GbcSerializer.Serialize(doc))!;
        node["formatVersion"] = version;
        if (corners is not null) node["lines"]![0]!["corners"] = System.Text.Json.Nodes.JsonNode.Parse(corners);
        return node.ToJsonString();
    }

    [Fact]
    public void Un_v5_se_abre_con_la_misma_geometria()
    {
        var back = GbcSerializer.Deserialize(Curve4Json(5, null));
        var expected = CatmullRom.Sample([new(0, 0), new(50, 30), new(100, 0), new(150, 40)]);
        var poly = back.LinePolyline(back.Lines[0]);
        Assert.Equal(expected.Count, poly.Count);
        for (var i = 0; i < poly.Count; i++) Assert.True(poly[i].NearlyEquals(expected[i], 1e-6));
        Assert.Empty(back.Lines[0].Corners);
    }

    [Fact]
    public void Un_v6_con_esquina_valida_se_abre() =>
        Assert.True(GbcSerializer.Deserialize(Curve4Json(6, "[1]")).Lines[0].IsCorner(1));

    [Theory]
    [InlineData("[0]")]
    [InlineData("[3]")]
    [InlineData("[\"a\"]")]
    [InlineData("5")]
    public void Esquina_fuera_de_rango_se_rechaza(string corners) =>
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(Curve4Json(6, corners)));
}

using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Marker;

public class MarkerTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int square;
    private readonly int small;

    public MarkerTests()
    {
        stack = new UndoStack(doc);
        square = Piece(Vec2.Zero, 100, 100);
        small = Piece(new Vec2(300, 0), 50, 20);
    }

    private int Piece(Vec2 at, double w, double h)
    {
        var rect = Construct.Rectangle(at, w, h);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, seamMm: 0);
        stack.Execute(c);
        // Hilo vertical, como al escribir estas pruebas (desde la 0.27 sale horizontal por defecto).
        stack.Execute(new SetGrainCommand(c.CreatedId, at + new Vec2(w / 2, h * 0.2), at + new Vec2(w / 2, h * 0.8)));
        return c.CreatedId;
    }

    private static MarkerInstance I(int piece, int size = 2, int copy = 0) => new(piece, size, copy);

    private Markers.Marker With(params Placement[] placements) =>
        doc.Marker with { FabricWidthMm = 200, Placements = placements };

    [Fact]
    public void Default_Is150cm_OneOfBaseSize()
    {
        Assert.Equal(1500, doc.Marker.FabricWidthMm, 9);
        Assert.Equal([0, 0, 1, 0, 0], doc.Marker.SizeQuantities);
        Assert.Equal(2, MarkerGeometry.RequiredInstances(doc, doc.Marker).Count);
    }

    [Fact]
    public void RequiredInstances_QuantitiesTimesCopies()
    {
        var m = doc.Marker with { SizeQuantities = [1, 2, 0, 0, 0], PieceCopies = new Dictionary<int, int> { [square] = 2 } };
        var all = MarkerGeometry.RequiredInstances(doc, m);
        Assert.Equal(6, all.Count(i => i.PieceId == square));
        Assert.Equal(3, all.Count(i => i.PieceId == small));
    }

    [Fact]
    public void Shape_IsNormalizedToOrigin()
    {
        var shape = MarkerGeometry.InstanceShape(doc, doc.Marker, I(small));
        Assert.Equal(0, shape.Min(p => p.X), 9);
        Assert.Equal(0, shape.Min(p => p.Y), 9);
        // 0.21: entra con el hilo (vertical en el patrón) a lo largo de la tela: 20 de largo × 50 de ancho.
        Assert.Equal(20, shape.Max(p => p.X), 9);
        Assert.Equal(50, shape.Max(p => p.Y), 9);
    }

    [Fact]
    public void Placed_RotatedAndFlipped_KeepBoundingBox()
    {
        foreach (var (rot, flip) in new[] { (true, false), (false, true), (true, true) })
        {
            var shape = MarkerGeometry.PlacedShape(doc, doc.Marker, new Placement(I(small), new Vec2(10, 20), rot, flip));
            Assert.Equal(10, shape.Min(p => p.X), 9);
            Assert.Equal(20, shape.Min(p => p.Y), 9);
            Assert.Equal(30, shape.Max(p => p.X), 9);
            Assert.Equal(70, shape.Max(p => p.Y), 9);
        }
    }

    [Fact]
    public void LengthAndEfficiency()
    {
        var m = With(new Placement(I(square), Vec2.Zero, false, false));
        Assert.Equal(100, MarkerGeometry.Length(doc, m), 9);
        Assert.Equal(50, MarkerGeometry.EfficiencyPercent(doc, m), 9);
    }

    [Fact]
    public void Overlapping_IsFlagged_TouchingIsNot()
    {
        var overlap = With(new Placement(I(square), Vec2.Zero, false, false), new Placement(I(small), new Vec2(90, 10), false, false));
        Assert.Equal([0, 1], MarkerGeometry.Problems(doc, overlap).Order());
        var touching = With(new Placement(I(square), Vec2.Zero, false, false), new Placement(I(small), new Vec2(100, 10), false, false));
        Assert.Empty(MarkerGeometry.Problems(doc, touching));
    }

    [Fact]
    public void ContainedPiece_IsFlagged()
    {
        var inside = With(new Placement(I(square), Vec2.Zero, false, false), new Placement(I(small), new Vec2(20, 20), false, false));
        Assert.Equal(2, MarkerGeometry.Problems(doc, inside).Count);
    }

    [Fact]
    public void OutsideFabric_IsFlagged()
    {
        var m = With(new Placement(I(square), new Vec2(0, 150), false, false));
        Assert.Equal([0], MarkerGeometry.Problems(doc, m));
    }

    [Fact]
    public void BumpLeft_StopsAtNeighbour()
    {
        var m = With(new Placement(I(square), Vec2.Zero, false, false));
        var moved = MarkerGeometry.BumpLeft(doc, m, new Placement(I(small), new Vec2(500, 30), false, false));
        Assert.Equal(100, moved.Offset.X, 2);
        Assert.Equal(30, moved.Offset.Y, 9);
    }

    [Fact]
    public void BumpLeft_StopsAtFabricStart()
    {
        var moved = MarkerGeometry.BumpLeft(doc, With(), new Placement(I(small), new Vec2(500, 30), false, false));
        Assert.Equal(0, moved.Offset.X, 2);
    }

    [Fact]
    public void SetMarker_Undo()
    {
        var before = doc.Marker;
        stack.Execute(new SetMarkerCommand(With(new Placement(I(square), Vec2.Zero, false, false)), "Colocar"));
        Assert.Single(doc.Marker.Placements);
        stack.Undo();
        Assert.Equal(before, doc.Marker);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void SetMarker_InvalidWidth_Throws(double width) =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetMarkerCommand(doc.Marker with { FabricWidthMm = width }, "x")));

    [Fact]
    public void Placements_OfDeletedPiece_AreIgnored()
    {
        stack.Execute(new SetMarkerCommand(With(new Placement(I(small), Vec2.Zero, false, false)), "x"));
        stack.Execute(new DeletePieceCommand(small));
        Assert.Empty(MarkerGeometry.ValidPlacements(doc, doc.Marker));
        Assert.Equal(0, MarkerGeometry.Length(doc, doc.Marker), 9);
    }

    [Fact]
    public void RoundTrip_File()
    {
        stack.Execute(new SetMarkerCommand(doc.Marker with
        {
            FabricWidthMm = 1400,
            SizeQuantities = [0, 1, 2, 0, 0],
            PieceCopies = new Dictionary<int, int> { [square] = 2 },
            Placements = [new Placement(I(square, 1, 0), new Vec2(10, 20), true, false), new Placement(I(small, 2, 1), new Vec2(300, 0), false, true)],
        }, "x"));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Marker, back.Marker);
    }
}

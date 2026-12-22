using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.40: piezas alineadas que se montan. Antes no se detectaban, y al arrimar una cinturilla se metía debajo de la otra.</summary>
public class MarkerOverlapTests
{
    private static Vec2[] Box(double x, double y, double w, double h) => [new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h)];

    [Theory]
    [InlineData(50, 0, 120, 120, true)] // corrida a lo largo
    [InlineData(0, 50, 120, 120, true)] // corrida a lo ancho
    [InlineData(0, 0, 120, 120, true)] // justo encima
    [InlineData(30, 0, 60, 120, true)] // metida dentro, de borde a borde
    [InlineData(-30, 30, 200, 40, true)] // en cruz
    [InlineData(120, 0, 120, 120, false)] // se tocan por un lado
    [InlineData(0, 120, 120, 120, false)]
    [InlineData(120, 60, 120, 120, false)]
    [InlineData(120, 120, 120, 120, false)] // se tocan por la esquina
    public void Rectangulos_alineados(double x, double y, double w, double h, bool overlap)
    {
        Assert.Equal(overlap, MarkerGeometry.Overlaps(Box(0, 0, 120, 120), Box(x, y, w, h)));
        Assert.Equal(overlap, MarkerGeometry.Overlaps(Box(x, y, w, h), [.. Box(0, 0, 120, 120).Reverse()]));
    }

    /// <summary>Una pieza en U con otra encajada en su hueco, tocándola por tres lados: no se montan.</summary>
    [Fact]
    public void Encajada_en_el_hueco_de_otra()
    {
        Vec2[] u = [new(0, 0), new(300, 0), new(300, 200), new(200, 200), new(200, 100), new(100, 100), new(100, 200), new(0, 200)];
        Assert.False(MarkerGeometry.Overlaps(u, Box(100, 100, 100, 100)));
        Assert.True(MarkerGeometry.Overlaps(u, Box(100, 90, 100, 100)));
        Assert.True(MarkerGeometry.Overlaps(u, u));
    }

    [Fact]
    public void Al_arrimar_se_para_en_la_pieza_alineada()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 100, 100);
        stack.Execute(rect);
        var piece = new CreatePieceCommand(rect.CreatedLineIds, "Cinturilla", 10);
        stack.Execute(piece);
        var marker = GebeCAD.Core.Markers.Marker.CreateDefault(doc.Sizes) with
        {
            SizeQuantities = [0, 0, 2, 0, 0],
            Placements = [new Placement(new MarkerInstance(piece.CreatedId, 2, 0), Vec2.Zero, false, false)],
        };
        var placed = MarkerGeometry.BumpLeft(doc, marker, new Placement(new MarkerInstance(piece.CreatedId, 2, 1), new Vec2(700, 0), false, false));
        Assert.Equal(120, placed.Offset.X, 0.05);
    }
}

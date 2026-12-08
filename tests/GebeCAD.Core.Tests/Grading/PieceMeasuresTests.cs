using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.18 #11: medidas de la pieza en todas las tallas.</summary>
public class PieceMeasuresTests
{
    [Fact]
    public void Perimetros_y_area_en_cada_talla()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, null, 0);
        stack.Execute(create);
        // Los dos puntos de la derecha se van 10 mm a la derecha por talla: el ancho crece 10 por salto.
        var right = doc.Points.Where(p => Math.Abs(p.Position.X - 100) < 1e-9).Select(p => p.Id).ToArray();
        stack.Execute(new SetGradesCommand(right, Enumerable.Repeat(new Vec2(10, 0), doc.Sizes.StepCount).ToArray()));

        var rows = PieceMeasures.BySize(doc, create.CreatedId);
        Assert.Equal(doc.Sizes.Count, rows.Count);
        var k = doc.Sizes.BaseIndex;
        Assert.Equal(doc.Sizes.Names[k], rows[k].Size);
        Assert.Equal(600, rows[k].SewPerimeterMm, 6);
        Assert.Equal(20000, rows[k].AreaMm2, 6);
        Assert.Equal(620, rows[k + 1].SewPerimeterMm, 6);
        Assert.Equal(22000, rows[k + 1].AreaMm2, 6);
    }
}

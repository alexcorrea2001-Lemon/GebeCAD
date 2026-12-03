using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

public class PreviewCopyTests
{
    [Fact]
    public void La_copia_de_vista_previa_no_toca_el_original()
    {
        var doc = new PatternDocument();
        new UndoStack(doc).Execute(Construct.Rectangle(new Vec2(0, 0), 100, 50));
        var copy = doc.CloneForPreview();
        var cmd = LineEdits.Translate(copy, copy.Lines[0].Id, new Vec2(5, 5));
        cmd.Do(copy);
        Assert.NotEqual(doc.Points[0].Position, copy.Points[0].Position);
        Assert.True(doc.Points[0].Position.NearlyEquals(new(0, 0)));
    }

    [Fact]
    public void La_version_cambia_con_cada_cambio()
    {
        var doc = new PatternDocument();
        var v = doc.Version;
        new UndoStack(doc).Execute(new AddPointCommand(new Vec2(1, 1)));
        Assert.NotEqual(v, doc.Version);
    }

    [Fact]
    public void Alinear_respecto_a_dos_posiciones()
    {
        var doc = new PatternDocument();
        var s = new UndoStack(doc);
        var p = new AddPointCommand(new Vec2(10, 7));
        s.Execute(p);
        s.Execute(PointEdits.AlignThrough(doc, new Vec2(0, 0), new Vec2(0, 50), [p.CreatedId]));
        Assert.True(doc.FindPoint(p.CreatedId)!.Position.NearlyEquals(new(0, 7)));
    }
}

using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

public class ApplyEditCommandTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public ApplyEditCommandTests()
    {
        stack = new UndoStack(doc);
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 100, 50));
    }

    private string State() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Name}:{p.Position}:{(p.Grade is null ? "-" : string.Join(",", p.Grade))}"))
        + "|" + string.Join(";", doc.Lines) + "|" + string.Join(";", doc.Pieces);

    [Fact]
    public void Undo_deja_el_documento_igual()
    {
        var before = State();
        var line = doc.Lines[0];
        var cmd = new ApplyEditCommand("Prueba", d =>
        {
            var b = new EditBatch();
            var id = b.NewId(d);
            b.AddedPoints.Add((id, new Vec2(50, -10), null));
            b.MovedPoints[line.StartPointId] = new Vec2(-5, -5);
            b.ReplacedLines.Add(line.WithPoints([line.StartPointId, id, line.EndPointId], []));
            return b;
        });
        stack.Execute(cmd);
        Assert.NotEqual(before, State());
        Assert.Equal(3, doc.FindLine(line.Id)!.PointIds.Count);
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Redo_no_reserva_ids_nuevos()
    {
        var cmd = new ApplyEditCommand("Prueba", d =>
        {
            var b = new EditBatch();
            b.AddedPoints.Add((b.NewId(d), new Vec2(1, 1), null));
            return b;
        });
        stack.Execute(cmd);
        var next = doc.NextId;
        var after = State();
        stack.Undo();
        stack.Redo();
        Assert.Equal(next, doc.NextId);
        Assert.Equal(after, State());
    }

    [Fact]
    public void Lote_invalido_no_cambia_nada()
    {
        var before = State();
        var line = doc.Lines[0];
        var cmd = new ApplyEditCommand("Prueba", _ =>
        {
            var b = new EditBatch();
            b.MovedPoints[line.StartPointId] = new Vec2(-5, -5);
            b.ReplacedLines.Add(line.WithPoints([line.StartPointId, 9999], []));
            return b;
        });
        Assert.Throws<ArgumentException>(() => stack.Execute(cmd));
        Assert.Equal(before, State());
    }

    [Fact]
    public void No_se_borra_un_punto_en_uso()
    {
        var before = State();
        var cmd = new ApplyEditCommand("Prueba", d =>
        {
            var b = new EditBatch();
            b.RemovedPoints.Add(d.Lines[0].StartPointId);
            return b;
        });
        Assert.Throws<ArgumentException>(() => stack.Execute(cmd));
        Assert.Equal(before, State());
    }

    [Fact]
    public void Borrar_y_deshacer_conserva_el_orden()
    {
        var before = State();
        var line = doc.Lines[1];
        stack.Execute(new ApplyEditCommand("Prueba", _ =>
        {
            var b = new EditBatch();
            b.RemovedLines.Add(line.Id);
            return b;
        }));
        Assert.Equal(3, doc.Lines.Count);
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Coordenada_fuera_de_limites_se_rechaza()
    {
        var cmd = new ApplyEditCommand("Prueba", d =>
        {
            var b = new EditBatch();
            b.MovedPoints[d.Points[0].Id] = new Vec2(double.NaN, 0);
            return b;
        });
        Assert.Throws<ArgumentException>(() => stack.Execute(cmd));
    }
}

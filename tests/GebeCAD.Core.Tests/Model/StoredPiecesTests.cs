using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.20 «Enviar al menú»: piezas guardadas aparte, fuera de la mesa, que se sacan cuando hacen falta.</summary>
public class StoredPiecesTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int a;
    private readonly int b;

    public StoredPiecesTests()
    {
        stack = new UndoStack(doc);
        a = Piece(Vec2.Zero);
        b = Piece(new Vec2(300, 0));
    }

    private int Piece(Vec2 at)
    {
        var rect = Construct.Rectangle(at, 100, 100);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(c);
        return c.CreatedId;
    }

    [Fact]
    public void Pieza_aparte_no_esta_en_la_mesa_ni_en_la_marcada()
    {
        stack.Execute(new StorePiecesCommand([b], store: true));
        Assert.True(doc.IsStored(b));
        Assert.Null(doc.PieceAt(new Vec2(350, 50)));
        Assert.NotNull(doc.PieceAt(new Vec2(50, 50)));
        var (lines, points) = doc.HiddenGeometry();
        Assert.True(doc.PieceOf(b).Edges.All(e => lines.Contains(e.LineId)));
        Assert.Equal(4, points.Count);
        Assert.DoesNotContain(MarkerGeometry.RequiredInstances(doc, doc.Marker), i => i.PieceId == b);

        stack.Undo();
        Assert.False(doc.IsStored(b));
        Assert.Empty(doc.HiddenGeometry().Lines);
    }

    [Fact]
    public void Sacarla_la_devuelve_y_se_guarda_en_el_archivo()
    {
        stack.Execute(new StorePiecesCommand([a, b], store: true));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.True(back.IsStored(a) && back.IsStored(b));
        stack.Execute(new StorePiecesCommand([a], store: false));
        Assert.False(doc.IsStored(a));
        Assert.True(doc.IsStored(b));
    }

    [Fact]
    public void Lineas_compartidas_con_una_pieza_en_la_mesa_se_siguen_viendo()
    {
        // Una pieza hecha con las mismas líneas que la otra: al guardar una, sus líneas siguen en la mesa.
        var twin = new CreatePieceCommand(doc.PieceOf(a).Edges.Select(e => e.LineId).ToArray());
        stack.Execute(twin);
        stack.Execute(new StorePiecesCommand([twin.CreatedId], store: true));
        Assert.Empty(doc.HiddenGeometry().Lines);
    }

    [Fact]
    public void Nada_que_guardar_lo_explica() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new StorePiecesCommand([], store: true)));
}

using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Tests.Construction;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.30: nombres de línea (hasta 10 letras) y copiarlos de una pieza a otra.</summary>
public class LineNamesTests : LinesFixture
{
    [Fact]
    public void Poner_cambiar_y_quitar()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(LineNames.Set(Doc, id, " SISA "));
        Assert.Equal("SISA", Doc.LineOf(id).Name);
        Stack.Execute(LineNames.Set(Doc, id, ""));
        Assert.Null(Doc.LineOf(id).Name);
        Stack.Undo();
        Assert.Equal("SISA", Doc.LineOf(id).Name);
        Assert.Throws<ArgumentException>(() => LineNames.Set(Doc, id, "ONCELETRAS1"));
        Assert.Throws<ArgumentException>(() => LineNames.Set(Doc, id, "SISA"));
    }

    [Fact]
    public void El_nombre_sigue_al_cortar_y_al_mover_la_pieza()
    {
        var (piece, lines) = Box();
        Stack.Execute(LineNames.Set(Doc, lines[0], "BAJO"));
        Stack.Execute(LineEdits.Split(Doc, lines[0], true, 50));
        Assert.Equal("BAJO", Doc.LineOf(lines[0]).Name);
        Stack.Execute(PieceEdits.Mirror(Doc, piece, lines[1]));
        Assert.Equal(2, Doc.Lines.Count(l => l.Name == "BAJO"));
    }

    [Fact]
    public void Copiar_uno()
    {
        var a = Line([new(0, 0), new(100, 0)]);
        var b = Line([new(0, 50), new(100, 50)]);
        Assert.Throws<ArgumentException>(() => LineNames.Copy(Doc, a, b));
        Stack.Execute(LineNames.Set(Doc, a, "SISA"));
        Stack.Execute(LineNames.Copy(Doc, a, b));
        Assert.Equal("SISA", Doc.LineOf(b).Name);
    }

    [Fact]
    public void Copiar_todo_el_contorno()
    {
        var (first, lines) = Box();
        for (var i = 0; i < 4; i++) Stack.Execute(LineNames.Set(Doc, lines[i], $"L{i}"));
        var rect = Construct.Rectangle(new Vec2(300, 0), 80, 40);
        Stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        Stack.Execute(create);
        Stack.Execute(LineNames.CopyContour(Doc, first, lines[0], create.CreatedId, rect.CreatedLineIds[1]));
        Assert.Equal(["L3", "L0", "L1", "L2"], rect.CreatedLineIds.Select(id => Doc.LineOf(id).Name!));
        Stack.Execute(LineEdits.Split(Doc, rect.CreatedLineIds[0], true, 20));
        Assert.Throws<ArgumentException>(() => LineNames.CopyContour(Doc, first, lines[0], create.CreatedId, rect.CreatedLineIds[1]));
    }

    [Fact]
    public void Se_guarda_y_se_abre()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(LineNames.Set(Doc, id, "TALLE"));
        Assert.True(GbcSerializer.FormatVersion >= 15);
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal("TALLE", opened.LineOf(id).Name);
    }
}

using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

/// <summary>0.28: menú del botón derecho del lienzo.</summary>
public class CanvasMenuTests
{
    private static string[] Ids(CanvasMenuContext c) => CanvasMenu.Items(c).Select(i => i.Id).ToArray();
    private static CanvasMenuItem Item(CanvasMenuContext c, string id) => CanvasMenu.Items(c).Single(i => i.Id == id);

    [Fact]
    public void Con_herramienta_lo_primero_es_Aceptar_y_Cancelar() =>
        Assert.Equal(["ok", "cancel"], Ids(new CanvasMenuContext { ToolActive = true }).Take(2));

    /// <summary>0.52.1: como en AccuMark («Cancel — exits the commands and cancels any changes»), y que se lea en el menú.</summary>
    [Fact]
    public void Cancelar_dice_que_sale() => Assert.Equal("Cancelar y salir", Item(new CanvasMenuContext { ToolActive = true }, "cancel").Text);

    [Fact]
    public void Situar_un_punto_ofrece_las_siete_formas()
    {
        var c = new CanvasMenuContext { ToolActive = true, PlacesPoints = true, PointMode = "point.mid" };
        Assert.Equal(["point.normal", "point.mid", "point.divide", "point.step", "point.cross", "point.perp", "point.tangent", "point.from"],
            Ids(c).Where(i => i.StartsWith("point.")));
        Assert.True(Item(c, "point.mid").Checked);
        Assert.False(Item(c, "point.normal").Checked);
    }

    [Fact]
    public void Dibujar_una_linea_ofrece_tramos()
    {
        var c = new CanvasMenuContext { ToolActive = true, DrawsLine = true, LinePoints = 3, Curve = true };
        Assert.Equal(["line.straight", "line.curve", "line.horizontal", "line.vertical", "line.perp", "line.follow", "line.undo", "line.close", "line.finish"],
            Ids(c).Where(i => i.StartsWith("line.")));
        Assert.True(Item(c, "line.curve").Checked);
        Assert.All(CanvasMenu.Items(c).Where(i => i.Id.StartsWith("line.")), i => Assert.True(i.Enabled));
    }

    [Fact]
    public void Lo_que_no_se_puede_todavia_sale_apagado()
    {
        var c = new CanvasMenuContext { ToolActive = true, DrawsLine = true, LinePoints = 1 };
        Assert.False(Item(c, "line.perp").Enabled);
        Assert.False(Item(c, "line.follow").Enabled);
        Assert.False(Item(c, "line.close").Enabled);
        Assert.False(Item(c, "line.finish").Enabled);
        Assert.True(Item(c, "line.undo").Enabled);
        Assert.True(Item(c, "line.horizontal").Enabled);
    }

    [Fact]
    public void Sin_herramienta_ofrece_deshacer_pieza_y_ajustes()
    {
        var c = new CanvasMenuContext { CanUndo = true, HasPiece = true };
        Assert.Equal(["undo", "redo", "info", "storePiece", "removePiece", "deleteSelection", "selectAll", "settings"], Ids(c));
        Assert.True(Item(c, "undo").Enabled);
        Assert.False(Item(c, "redo").Enabled);
        Assert.True(Item(c, "removePiece").Enabled);
        Assert.False(Item(c, "deleteSelection").Enabled);
    }
}

using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

public class RichTextTests
{
    [Fact]
    public void Negrita_y_texto_normal()
    {
        var b = Assert.Single(RichText.Parse("**Mover paralelo**: desplaza"));
        Assert.Equal(RichBlockKind.Paragraph, b.Kind);
        Assert.Equal([new RichRun("Mover paralelo", true), new RichRun(": desplaza", false)], b.Runs);
    }

    [Fact]
    public void Vinetas_con_guion_o_asterisco()
    {
        var blocks = RichText.Parse("- uno\n* **dos** tres");
        Assert.Equal(2, blocks.Count);
        Assert.All(blocks, b => Assert.Equal(RichBlockKind.Bullet, b.Kind));
        Assert.Equal("uno", blocks[0].Runs[0].Text);
        Assert.Equal(new RichRun("dos", true), blocks[1].Runs[0]);
    }

    [Fact]
    public void Titulos()
    {
        var b = Assert.Single(RichText.Parse("## [0.12.0]"));
        Assert.Equal(RichBlockKind.Heading, b.Kind);
        Assert.Equal("[0.12.0]", b.Runs[0].Text);
    }

    [Fact]
    public void Lineas_seguidas_se_unen_y_la_vacia_separa()
    {
        var blocks = RichText.Parse("uno\ndos\n\ntres");
        Assert.Equal(2, blocks.Count);
        Assert.Equal("uno dos", string.Concat(blocks[0].Runs.Select(r => r.Text)));
        Assert.Equal("tres", blocks[1].Runs[0].Text);
    }

    [Fact]
    public void Continuacion_de_una_vineta()
    {
        var blocks = RichText.Parse("- uno\n  sigue");
        var b = Assert.Single(blocks);
        Assert.Equal("uno sigue", string.Concat(b.Runs.Select(r => r.Text)));
    }

    [Fact]
    public void Negrita_sin_cerrar_se_deja_tal_cual() =>
        Assert.Equal("**sin cerrar", string.Concat(Assert.Single(RichText.Parse("**sin cerrar")).Runs.Select(r => r.Text)));

    [Fact]
    public void Codigo_se_muestra_sin_comillas() =>
        Assert.Equal("usa 12,5+3 aquí", string.Concat(Assert.Single(RichText.Parse("usa `12,5+3` aquí")).Runs.Select(r => r.Text)));

    [Fact]
    public void Vacio_y_nulo()
    {
        Assert.Empty(RichText.Parse(null));
        Assert.Empty(RichText.Parse("  \n\n "));
    }

    [Fact]
    public void Fin_de_linea_de_Windows() => Assert.Equal(2, RichText.Parse("- a\r\n- b\r\n").Count);
}

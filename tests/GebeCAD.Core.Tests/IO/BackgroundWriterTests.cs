using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.IO;

public class BackgroundWriterTests
{
    [Fact]
    public void Guarda_en_orden_y_solo_lo_ultimo_de_cada_cosa()
    {
        var done = new List<string>();
        var errors = new List<Exception>();
        var writer = new BackgroundWriter(errors.Add);
        using var hold = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        writer.Enqueue("primero", () =>
        {
            started.Set();
            hold.Wait();
            done.Add("primero");
        });
        started.Wait();
        writer.Enqueue("ajustes", () => done.Add("ajustes 1"));
        writer.Enqueue("copia", () => throw new IOException("disco lleno"));
        writer.Enqueue("ajustes", () => done.Add("ajustes 2"));
        hold.Set();
        writer.Flush();
        Assert.Equal(["primero", "ajustes 2"], done);
        Assert.Single(errors);
        // Un error no lo deja parado.
        writer.Enqueue("ajustes", () => done.Add("ajustes 3"));
        writer.Flush();
        Assert.Equal("ajustes 3", done[^1]);
    }

    [Fact]
    public void La_copia_de_recuperacion_es_la_foto_del_momento()
    {
        var folder = Path.Combine(Path.GetTempPath(), "gebecad-" + Guid.NewGuid().ToString("N"));
        try
        {
            var doc = new PatternDocument();
            var mine = new RecoveryStore(folder, "yo");
            var later = mine.Snapshot(doc, null);
            // Lo que se dibuja después no entra en la copia ya pedida.
            new GebeCAD.Core.Commands.AddPointCommand(new GebeCAD.Core.Geometry.Vec2(1, 2)).Do(doc);
            later();
            var other = new RecoveryStore(folder, "otra");
            Assert.Empty(other.Read(Assert.Single(other.FindOrphans())).Points);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}

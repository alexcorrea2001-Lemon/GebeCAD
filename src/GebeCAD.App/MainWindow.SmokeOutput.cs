using System.IO;
using System.Text;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>
    /// 0.22 Salida: DXF a un archivo y de vuelta, PLT a un archivo, y las hojas de la impresión a escala real (sin
    /// imprimir). Trabaja en un documento nuevo y en la carpeta temporal.
    /// </summary>
    private void RunOutputSmokeTest()
    {
        void Fail(string what) => throw new InvalidOperationException(what);
        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        foreach (var (x, name) in new[] { (0.0, "Delantero"), (500.0, "Espalda") })
        {
            var rect = Construct.Rectangle(new Vec2(x, 0), 300, 600);
            if (editor.TryExecute(rect) is { } e1) Fail(e1);
            if (editor.TryExecute(new CreatePieceCommand(rect.CreatedLineIds, name)) is { } e2) Fail(e2);
        }
        var folder = Path.Combine(Path.GetTempPath(), "gebecad-humo");
        Directory.CreateDirectory(folder);

        var dxfPath = Path.Combine(folder, "prueba.dxf");
        File.WriteAllText(dxfPath, AamaDxf.Write(editor.Document, new DxfOptions(DxfFlavor.Aama, true, "Prueba"), DateTime.Now), Encoding.Latin1);
        var back = AamaDxf.Read(File.ReadAllText(dxfPath, Encoding.Latin1)).Document;
        if (back.Pieces.Count != 2 || back.Pieces.All(p => p.Name != "Espalda")) Fail("DXF: al volver a leerlo no salen las dos piezas.");

        var pltPath = Path.Combine(folder, "prueba.plt");
        File.WriteAllText(pltPath, Hpgl.Write(CurrentPlot()), Encoding.Latin1);
        if (new FileInfo(pltPath).Length < 100) Fail("PLT: el archivo salió vacío.");

        // A4 vertical (19 × 27,7 cm útiles): 82 × 62 cm de patrón con margen → 5 columnas × 3 filas.
        var pages = PrintPages(CurrentPlot(), 190, 277);
        var (min, max) = CurrentPlot().Bounds;
        var expected = PrintTiles.Layout(min - new Vec2(5, 5), max + new Vec2(5, 5), 190, 277 - 8, PrintOverlapMm).Count;
        if (pages.Count != expected || pages.Count < 2) Fail($"Impresión: salen {pages.Count} hojas y se esperaban {expected}.");
        editor.Reset(saved);
    }
}

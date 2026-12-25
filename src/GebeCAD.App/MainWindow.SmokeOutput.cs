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
    /// 0.22 Salida: DXF a un archivo y de vuelta y «Imprimir y plotter». Trabaja en un documento nuevo y en la carpeta temporal.
    /// </summary>
    private void RunOutputSmokeTest(Func<string, string?> shot)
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

        RunPlotSmokeTest(shot, folder);
        editor.Reset(saved);
    }

    /// <summary>
    /// 0.41 «Imprimir y plotter»: tallas aparte y una encima de otra, en un rollo y en hojas, una talla que no existe, el archivo del plotter, las hojas
    /// dibujadas, y la marcada con piquetes y datos.
    /// </summary>
    private void RunPlotSmokeTest(Func<string, string?> shot, string folder)
    {
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Imprimir y plotter: " + what);
        }
        void Settle()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        }
        void Picture(PlotWindow window, string name)
        {
            Settle();
            if (shot(name) is { } path) SaveWindowImage(window, path);
        }

        editor.Reset(ReviewPattern());
        if (editor.TryExecute(new SetModelCommand(GebeCAD.Core.Production.GarmentModel.Empty with { Reference = "313", Description = "Blusa con tapeta" })) is { } noModel) Expect(false, noModel);
        var sizes = editor.Document.Sizes.Count;
        settings.PiecePlot = PiecePlot.Default with { Sizes = PlotSizes.All, PaperWidthMm = 1600 };
        var window = NewPlotWindow(sheets: false);
        window.Show();
        Expect(window.Headline.Contains("de papel") && window.Sheet.Paths.Count(p => p.Kind == PlotKind.Cut) == 2 * sizes, $"no salen todas las tallas. {window.Headline} {window.Says}");
        Picture(window, "imprimir.png");
        var pltPath = Path.Combine(folder, "prueba.plt");
        File.WriteAllText(pltPath, Hpgl.Write(window.Sheet), Encoding.Latin1);
        Expect(new FileInfo(pltPath).Length > 1000, "el archivo del plotter salió vacío.");
        window.PointFirst();
        Picture(window, "imprimir-senalada.png");
        window.ToggleSize(0);
        Expect(window.Pieces.Sizes == PlotSizes.Chosen && window.Sheet.Paths.Count(p => p.Kind == PlotKind.Cut) == 2 * (sizes - 1), "al apagar una talla no se quita del papel.");
        for (var k = 1; k < sizes; k++) window.ToggleSize(k);
        Expect(window.Pieces.Sizes == PlotSizes.Base && window.SizeOn(editor.Document.Sizes.BaseIndex), "al apagar todas las tallas no vuelve la base.");
        window.Use(window.Pieces with { Sizes = PlotSizes.All, Chosen = "", Nested = true, JoinGrades = true });
        Expect(window.Sheet.Paths.Any(p => p.Kind == PlotKind.Guide), "no une los puntos de las tallas.");
        Picture(window, "imprimir-apiladas.png");
        window.Use(window.Pieces with { SizeOnEdge = true });
        Picture(window, "imprimir-talla-borde.png");
        window.Use(window.Pieces with { SizeOnEdge = false, Sizes = PlotSizes.Chosen, Chosen = "99" });
        Expect(window.Says.Contains("99"), "no avisa de una talla que no existe.");
        window.Use(PiecePlot.Default);
        // 1.1.1: sin ninguna pieza no se cuelga, ni en rollo ni en hojas.
        window.TogglePieces(false);
        Picture(window, "imprimir-rollo-nada.png");
        Expect(!window.CanPrint && window.Sheet.Paths.Count == 0, "deja imprimir sin piezas.");
        window.Close();

        // En hojas A4: las mismas que se ven son las que se imprimen, y ninguna en blanco.
        window = NewPlotWindow(sheets: true);
        window.Show();
        Picture(window, "imprimir-hojas.png");
        window.ScrollDown();
        Picture(window, "imprimir-opciones.png");
        var page = PlotPaper.Default.Page;
        var pages = PlotWindow.PrintPages(window.Sheet, page, realSize: true);
        Expect(pages.Count == window.SheetCount && pages.Count > 1, $"se ven {window.SheetCount} hojas y se imprimen {pages.Count}.");
        if (shot("hoja.png") is { } sheetPath) SavePage(pages[0], page, sheetPath);
        window.TogglePieces(false);
        Picture(window, "imprimir-nada.png");
        Expect(!window.CanPrint && window.SheetCount == 0 && window.Headline == "No hay nada que sacar", "deja imprimir hojas sin piezas. " + window.Headline);
        window.TogglePieces(true);
        Expect(window.CanPrint && window.SheetCount == pages.Count, "al volver a marcar las piezas no salen las hojas.");
        window.Close();

        // La marcada, con lo de dentro de cada pieza.
        Expect(PlaceAll() is null, "no se pudo hacer la marcada.");
        MarkerModeButton.IsChecked = true;
        Settle();
        MarkerArea.FitToFabric();
        Settle();
        if (shot("marcada-piquetes.png") is { } markerPath) SaveScreenshot(markerPath);
        window = NewPlotWindow(sheets: false);
        window.Show();
        Expect(window.Sheet.Paths.Any(p => p.Kind == PlotKind.Notch) && window.Sheet.Paths.Any(p => p.Kind == PlotKind.Drill), "la marcada sale sin piquetes o sin taladros.");
        Picture(window, "imprimir-marcada.png");
        window.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        window = NewPlotWindow(sheets: false);
        window.Show();
        Picture(window, "imprimir-oscuro.png");
        window.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        PatternModeButton.IsChecked = true;
        Settle();
        settings.PiecePlot = null;
        settings.MarkerPlot = null;
        settings.PlotPaper = null;

        string? PlaceAll()
        {
            var doc = editor.Document;
            var (front, back) = (doc.Pieces[0].Id, doc.Pieces[1].Id);
            var b = doc.Sizes.BaseIndex;
            GebeCAD.Core.Markers.Placement At(int piece, int copy, double x, double y, bool turned, bool flipped) => new(new GebeCAD.Core.Markers.MarkerInstance(piece, b, copy), new Vec2(x, y), turned, flipped);
            var quantities = Enumerable.Range(0, doc.Sizes.Count).Select(k => k == b ? 2 : 0).ToArray();
            return editor.TryExecute(new SetMarkerCommand(doc.Marker with
            {
                FabricWidthMm = 1200, SizeQuantities = quantities, Settings = doc.Marker.Options with { Code = "M-12" },
                Placements = [At(front, 0, 10, 20, false, false), At(front, 1, 10, 320, false, true), At(back, 0, 10, 620, false, false), At(back, 1, 10, 910, true, false)],
            }, "Marcada"));
        }
    }

    /// <summary>Guarda una hoja de la impresión como imagen, sobre papel blanco.</summary>
    private static void SavePage(System.Windows.Media.DrawingVisual page, PaperPage size, string path)
    {
        const double perMm = 96 / 25.4;
        var (w, h) = ((int)(size.WidthMm * perMm), (int)(size.HeightMm * perMm));
        var paper = new System.Windows.Media.DrawingVisual();
        using (var dc = paper.RenderOpen()) dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new System.Windows.Rect(0, 0, w, h));
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        image.Render(paper);
        image.Render(page);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using var file = File.Create(path);
        png.Save(file);
    }
}

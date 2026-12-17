using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using GebeCAD.App.Chrome;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Output;
using Microsoft.Win32;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// 0.22 Salida: DXF AAMA/ASTM (exportar e importar), PLT para el plotter e impresión a escala real en hojas.
/// En la marcada se saca la marcada; en el patrón, las piezas en la talla base.
/// </summary>
public partial class MainWindow
{
    /// <summary>Solape entre hojas para pegarlas (mm).</summary>
    internal const double PrintOverlapMm = 10;

    private const double DipPerMm = 96 / 25.4;

    private void ImportDxf()
    {
        if (!ConfirmDiscardChanges()) return;
        var dialog = new OpenFileDialog { Filter = "DXF AAMA / ASTM|*.dxf", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        DxfImport result;
        try
        {
            result = AamaDxf.Read(File.ReadAllText(dialog.FileName, Encoding.Latin1));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            ShowError($"No se puede importar «{Path.GetFileName(dialog.FileName)}».\n\n{ex.Message}");
            return;
        }
        filePath = null;
        editor.Reset(result.Document);
        recovery.Clear();
        Surface.FitToDocument();
        ShowResult(result.Note + " Guárdalo como .gbc para no perder nada.");
    }

    private void ExportDxf()
    {
        if (editor.Document.PiecesOnTable.Count() == 0)
        {
            ShowMessage("No hay piezas que exportar.");
            return;
        }
        // Opciones: AAMA o ASTM, y solo la talla base o todas.
        var w = new Window();
        Setup(w, "Exportar DXF", 420);
        w.Owner = this;
        var aama = new RadioButton { Content = "AAMA (el más extendido)", IsChecked = true, Margin = new Thickness(0, 0, 0, 4) };
        var astm = new RadioButton { Content = "ASTM D6673" };
        var all = new CheckBox { Content = new TextBlock { Text = "Todas las tallas (nido escalado: un bloque por talla)", TextWrapping = TextWrapping.Wrap }, IsChecked = true, Margin = new Thickness(0, 10, 0, 0) };
        var name = Box(editor.Document.Model.Reference.Length > 0 ? editor.Document.Model.Reference : Path.GetFileNameWithoutExtension(filePath ?? "Modelo"));
        var ok = false;
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(DialogParts.Field("Nombre del modelo (Style Name)", name));
        panel.Children.Add(Caption("Formato"));
        panel.Children.Add(aama);
        panel.Children.Add(astm);
        panel.Children.Add(all);
        panel.Children.Add(Hint("Sin comprobar todavía en AccuMark: si al abrirlo allí falta algo, avisa."));
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        bar.Children.Add(PrimaryBtn("Exportar…", () =>
        {
            ok = true;
            w.Close();
        }));
        bar.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(14, 5, 14, 5) });
        panel.Children.Add(bar);
        w.Content = panel;
        w.ShowDialog();
        if (!ok) return;
        var options = new DxfOptions(astm.IsChecked == true ? DxfFlavor.Astm : DxfFlavor.Aama, all.IsChecked == true, name.Text.Trim().Length > 0 ? name.Text.Trim() : "Modelo");
        var save = new SaveFileDialog { Filter = "DXF|*.dxf", DefaultExt = ".dxf", FileName = SafeName(options.StyleName) + ".dxf" };
        if (save.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(save.FileName, AamaDxf.Write(editor.Document, options, DateTime.Now), Encoding.Latin1);
            ShowResult($"DXF {(options.Flavor == DxfFlavor.Astm ? "ASTM" : "AAMA")} guardado: {Path.GetFileName(save.FileName)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError($"No se pudo guardar el DXF.\n\n{ex.Message}");
        }
    }

    /// <summary>Lo que se saca: la marcada si estás en Marcada; si no, el patrón en la talla base.</summary>
    internal PlotSheet CurrentPlot() => markerMode
        ? Plotting.FromMarker(editor.Document, editor.Document.Marker)
        : Plotting.FromPattern(editor.Document, editor.Document.Sizes.BaseIndex);

    private void ExportPlt()
    {
        var sheet = CurrentPlot();
        if (sheet.Paths.Count == 0)
        {
            ShowMessage("No hay nada que sacar.");
            return;
        }
        var save = new SaveFileDialog { Filter = "Plotter HP-GL|*.plt", DefaultExt = ".plt", FileName = (markerMode ? "Marcada" : "Patron") + ".plt" };
        if (save.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(save.FileName, Hpgl.Write(sheet), Encoding.Latin1);
            var (min, max) = sheet.Bounds;
            ShowResult($"PLT guardado ({(markerMode ? "marcada" : "patrón, talla base")}): {Units.Format(max.X - min.X)} × {Units.Format(max.Y - min.Y)} {Units.Symbol} a escala real.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError($"No se pudo guardar el PLT.\n\n{ex.Message}");
        }
    }

    private void PrintScale()
    {
        var sheet = CurrentPlot();
        if (sheet.Paths.Count == 0)
        {
            ShowMessage("No hay nada que imprimir.");
            return;
        }
        var print = new PrintDialog();
        if (print.ShowDialog() != true) return;
        var pageW = print.PrintableAreaWidth / DipPerMm;
        var pageH = print.PrintableAreaHeight / DipPerMm;
        IReadOnlyList<DrawingVisual> pages;
        try
        {
            pages = PrintPages(sheet, pageW, pageH);
        }
        catch (ArgumentException ex)
        {
            ShowError(ex.Message);
            return;
        }
        if (pages.Count > 1)
        {
            var ask = new AppDialog(this, DialogKind.Question, "Imprimir a escala real",
                $"Salen {pages.Count} hojas para pegar (con {Units.Format(PrintOverlapMm)} {Units.Symbol} de solape). Cada hoja lleva su fila y columna y un cuadro de 10 cm para comprobar la escala.",
                ["Imprimir", "Cancelar"], 0, 1);
            ask.ShowDialog();
            if (ask.Choice != 0) return;
        }
        var doc = new FixedDocument();
        var size = new Size(print.PrintableAreaWidth, print.PrintableAreaHeight);
        doc.DocumentPaginator.PageSize = size;
        foreach (var visual in pages)
        {
            var page = new FixedPage { Width = size.Width, Height = size.Height };
            page.Children.Add(new VisualHost(visual));
            var content = new PageContent();
            ((System.Windows.Markup.IAddChild)content).AddChild(page);
            doc.Pages.Add(content);
        }
        print.PrintDocument(doc.DocumentPaginator, markerMode ? "GEBECAD marcada" : "GEBECAD patrón");
        ShowResult($"Enviadas {pages.Count} hoja{(pages.Count == 1 ? "" : "s")} a la impresora. Comprueba el cuadro de 10 cm con una regla.");
    }

    /// <summary>
    /// Páginas a escala real (1 mm = 1 mm): el patrón partido en hojas con solape, cada una con fila y columna, marcas
    /// de pegado y un cuadro de 10 × 10 cm para comprobar que la impresora no ha escalado.
    /// </summary>
    internal static IReadOnlyList<DrawingVisual> PrintPages(PlotSheet sheet, double pageWidthMm, double pageHeightMm)
    {
        var (min, max) = sheet.Bounds;
        // Un poco de aire alrededor y sitio abajo para el rótulo de la hoja.
        const double footer = 8;
        var tiles = PrintTiles.Layout(min - new Vec2(5, 5), max + new Vec2(5, 5), pageWidthMm, pageHeightMm - footer, PrintOverlapMm);
        var rows = tiles.Max(t => t.Row) + 1;
        var cols = tiles.Max(t => t.Col) + 1;
        var pen = new Pen(Brushes.Black, 0.6);
        var thin = new Pen(Brushes.Gray, 0.4) { DashStyle = new DashStyle([4, 4], 0) };
        var font = new Typeface("Segoe UI");
        var pages = new List<DrawingVisual>();
        foreach (var t in tiles)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var areaH = (pageHeightMm - footer) * DipPerMm;
                // Y hacia arriba en el patrón, hacia abajo en el papel.
                Point P(Vec2 v) => new((v.X - t.Origin.X) * DipPerMm, areaH - (v.Y - t.Origin.Y) * DipPerMm);
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, pageWidthMm * DipPerMm, areaH)));
                foreach (var path in sheet.Paths)
                {
                    if (path.Points.Count < 2) continue;
                    var g = new StreamGeometry();
                    using (var ctx = g.Open())
                    {
                        ctx.BeginFigure(P(path.Points[0]), false, path.Closed);
                        ctx.PolyLineTo(path.Points.Skip(1).Select(P).ToList(), true, false);
                    }
                    g.Freeze();
                    dc.DrawGeometry(null, path.Kind is PlotKind.Sew or PlotKind.Internal ? thin : pen, g);
                }
                foreach (var text in sheet.Texts)
                {
                    var ft = new FormattedText(text.Text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, Math.Max(text.HeightMm, 2.5) * DipPerMm, Brushes.Black, 1);
                    var at = P(text.At);
                    dc.DrawText(ft, new Point(at.X - ft.Width / 2, at.Y - ft.Height / 2));
                }
                // Marcas de pegado: dónde empieza el solape con la hoja de la derecha y la de arriba.
                if (t.Col < cols - 1) dc.DrawLine(thin, new Point((pageWidthMm - PrintOverlapMm) * DipPerMm, 0), new Point((pageWidthMm - PrintOverlapMm) * DipPerMm, areaH));
                if (t.Row < rows - 1) dc.DrawLine(thin, new Point(0, PrintOverlapMm * DipPerMm), new Point(pageWidthMm * DipPerMm, PrintOverlapMm * DipPerMm));
                dc.Pop();
                // Cuadro de 10 × 10 cm abajo a la izquierda, para comprobar la escala con una regla.
                var side = 100 * DipPerMm;
                if (pageWidthMm > 110 && pageHeightMm - footer > 110)
                {
                    dc.DrawRectangle(null, new Pen(Brushes.Black, 1), new Rect(4 * DipPerMm, areaH - side - 4 * DipPerMm, side, side));
                    var check = new FormattedText("10 × 10 cm", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 3 * DipPerMm, Brushes.Black, 1);
                    dc.DrawText(check, new Point(6 * DipPerMm, areaH - side - 2 * DipPerMm));
                }
                var label = new FormattedText($"GEBECAD · hoja {pages.Count + 1} de {tiles.Count} · fila {t.Row + 1} de {rows}, columna {t.Col + 1} de {cols} · escala real 1:1",
                    System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 3 * DipPerMm, Brushes.Black, 1);
                dc.DrawText(label, new Point(4 * DipPerMm, areaH + 2 * DipPerMm));
            }
            pages.Add(visual);
        }
        return pages;
    }

    private static string SafeName(string name)
    {
        var s = new string(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '_').ToArray()).Trim();
        return s.Length == 0 ? "Modelo" : s;
    }

    /// <summary>Pone un dibujo dentro de una página para imprimir.</summary>
    private sealed class VisualHost : FrameworkElement
    {
        private readonly Visual visual;

        public VisualHost(Visual visual)
        {
            this.visual = visual;
            AddVisualChild(visual);
        }

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => visual;
    }
}

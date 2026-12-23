using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Output;
using Microsoft.Win32;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// 0.22 Salida: DXF AAMA/ASTM (exportar e importar). Imprimir y el plotter van en su ventana (0.41).
/// </summary>
public partial class MainWindow
{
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
        ClearRecovery();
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

    /// <summary>«Imprimir y plotter» (0.41): el patrón, o la marcada si estás en Marcada.</summary>
    private PlotWindow NewPlotWindow(bool sheets)
    {
        var doc = editor.Document;
        var stacked = doc.PiecesOnTable.Select(p => (p.Id, At: Surface.StackPointOf(p.Id))).Where(x => x.At is not null).ToDictionary(x => x.Id, x => x.At!.Value);
        var name = doc.Model.Reference.Length > 0 ? doc.Model.Reference : filePath is not null ? Path.GetFileNameWithoutExtension(filePath) : markerMode ? "Marcada" : "Patrón";
        if (markerMode && doc.MarkerFabrics.Count > 1) name += " " + doc.Marker.Fabric;
        return new PlotWindow(doc, markerMode, sheets, settings.PiecePlot ?? PiecePlot.Default, settings.MarkerPlot ?? MarkerPlot.Default, settings.PlotPaper ?? PlotPaper.Default, stacked, SafeName(name),
            (pieces, marker, paper) =>
            {
                (settings.PiecePlot, settings.MarkerPlot, settings.PlotPaper) = (pieces.Normalized(), marker.Normalized(), paper);
                if (!smokeTest) settings.Save();
            }) { Owner = this };
    }

    private void OpenPlot(bool sheets)
    {
        if (!markerMode && !editor.Document.PiecesOnTable.Any())
        {
            ShowMessage("No hay piezas que sacar.");
            return;
        }
        NewPlotWindow(sheets).ShowDialog();
    }

    private static string SafeName(string name)
    {
        var s = new string(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '_').ToArray()).Trim();
        return s.Length == 0 ? "Modelo" : s;
    }
}

using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using GebeCAD.App.Chrome;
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
        ImportDxfWindow window;
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        try
        {
            window = new ImportDxfWindow(dialog.FileName) { Owner = this };
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            ShowError($"No se puede importar «{Path.GetFileName(dialog.FileName)}».\n\n{ex.Message}");
            return;
        }
        finally
        {
            System.Windows.Input.Mouse.OverrideCursor = null;
        }
        window.ShowDialog();
        if (window.Result is not { } result) return;
        filePath = null;
        editor.Reset(result.Document);
        ClearRecovery();
        if (result.Pieces.Any(p => p.Sizes > 1)) GradingToggle.IsChecked = true;
        Surface.FitToDocument();
        ShowResult(result.Note + " Guárdalo como .gbc para no perder nada.");
    }

    /// <summary>Piezas elegidas para una ventana de escalado, o un aviso si no se puede abrir.</summary>
    private bool CanGradePieces(int least, string missing)
    {
        var doc = editor.Document;
        if (doc.PiecesOnTable.Count() < least) ShowMessage(missing);
        else if (doc.Sizes.StepCount == 0) ShowMessage("Solo hay una talla. Pon las tallas en «Tabla de tallas» y vuelve.");
        else return true;
        return false;
    }

    private QuickGradeWindow NewQuickGradeWindow() => new(editor.Document, editor.SelectedPiece is { } p ? [p.Id] : [], c => editor.TryExecute(c)) { Owner = this };

    /// <summary>«Escalado rápido» (0.46): al terminar se ven todas las tallas.</summary>
    private void OpenQuickGrade()
    {
        if (!CanGradePieces(1, "Primero hace falta una pieza.")) return;
        var before = editor.Document.Version;
        NewQuickGradeWindow().ShowDialog();
        ShowSizesIfChanged(before);
    }

    private NestPiecesWindow NewNestPiecesWindow() => new(editor.Document, editor.SelectedPiece?.Id, c => editor.TryExecute(c)) { Owner = this };

    /// <summary>«Juntar tallas» (0.46).</summary>
    private void OpenNestPieces()
    {
        if (!CanGradePieces(2, "Hace falta la misma pieza dibujada al menos en dos tallas, cada una como una pieza.")) return;
        var before = editor.Document.Version;
        NewNestPiecesWindow().ShowDialog();
        ShowSizesIfChanged(before);
    }

    private void ShowSizesIfChanged(int before)
    {
        if (editor.Document.Version == before) return;
        GradingToggle.IsChecked = true;
        Surface.InvalidateVisual();
    }

    private void ExportDxf()
    {
        if (editor.Document.PiecesOnTable.Count() == 0)
        {
            ShowMessage("No hay piezas que exportar.");
            return;
        }
        var (w, chosen) = NewExportDxfWindow();
        w.ShowDialog();
        if (chosen() is not ({ } options, var withRules)) return;
        var save = new SaveFileDialog { Filter = "DXF|*.dxf", DefaultExt = ".dxf", FileName = SafeName(options.StyleName) + ".dxf" };
        if (save.ShowDialog(this) != true) return;
        try
        {
            if (withRules)
            {
                var (dxf, table) = AamaDxf.WriteWithRules(editor.Document, options, DateTime.Now);
                // El .rul se llama como el DXF; si ya hay uno de otra cosa, no se pisa sin preguntar.
                var beside = Path.ChangeExtension(save.FileName, ".rul");
                if (File.Exists(beside))
                {
                    var ask = new AppDialog(this, DialogKind.Question, "¿Sustituir la tabla de reglas?", $"Ya hay una «{Path.GetFileName(beside)}» en esa carpeta.", ["Sustituir", "Cancelar"], 0, 1);
                    ask.ShowDialog();
                    if (ask.Choice != 0) return;
                }
                File.WriteAllText(save.FileName, dxf, Encoding.Latin1);
                File.WriteAllText(beside, table, Encoding.Latin1);
                ShowResult($"Guardados {Path.GetFileName(save.FileName)} y su tabla de reglas {Path.GetFileName(beside)}. Envía los dos juntos.");
                return;
            }
            File.WriteAllText(save.FileName, AamaDxf.Write(editor.Document, options, DateTime.Now), Encoding.Latin1);
            ShowResult($"DXF {(options.Flavor == DxfFlavor.Astm ? "ASTM" : "AAMA")} guardado: {Path.GetFileName(save.FileName)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowError($"No se pudo guardar el DXF.\n\n{ex.Message}");
        }
    }

    /// <summary>Opciones de un DXF: AAMA o ASTM y qué tallas (todas dibujadas, la base con su tabla de reglas o solo la base).</summary>
    private (Window Window, Func<(DxfOptions? Options, bool Rules)> Chosen) NewExportDxfWindow()
    {
        var w = new Window();
        Setup(w, "Exportar DXF", 420);
        w.Owner = this;
        var aama = new RadioButton { Content = "AAMA (el más extendido)", IsChecked = true, Margin = new Thickness(0, 0, 0, 4) };
        var astm = new RadioButton { Content = "ASTM D6673" };
        // Las tallas pueden ir de dos maneras: dibujadas una a una, o la base con su tabla de reglas aparte.
        var several = editor.Document.Sizes.Count > 1;
        RadioButton Sizes(string what, string more, bool on) => new()
        {
            GroupName = "tallas", IsChecked = on, Margin = new Thickness(0, 0, 0, 8), VerticalContentAlignment = VerticalAlignment.Top,
            Content = new StackPanel { Children = { new TextBlock { Text = what, TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = more, FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap } } },
        };
        var all = Sizes("Todas, dibujadas una a una", "Un dibujo por talla en el mismo archivo.", several);
        var rules = Sizes("La base y su tabla de reglas", "Dos archivos con el mismo nombre, .dxf y .rul: envíalos juntos.", false);
        var only = Sizes("Solo la talla base", "Sin escalado.", !several);
        (all.IsEnabled, rules.IsEnabled) = (several, several);
        var name = Box(editor.Document.Model.Reference.Length > 0 ? editor.Document.Model.Reference : Path.GetFileNameWithoutExtension(filePath ?? "Modelo"));
        var ok = false;
        var panel = new StackPanel();
        panel.Children.Add(DialogParts.Field("Nombre del modelo (Style Name)", name));
        panel.Children.Add(Caption("Formato"));
        panel.Children.Add(aama);
        panel.Children.Add(astm);
        panel.Children.Add(new Border { Height = 12 });
        panel.Children.Add(Caption("Tallas"));
        panel.Children.Add(all);
        panel.Children.Add(rules);
        panel.Children.Add(only);
        if (editor.Document.SpecialSizes.Count > 0) panel.Children.Add(Hint("Los largos y las tallas a medida solo van con todas las tallas dibujadas."));
        panel.Children.Add(Hint("Sin comprobar todavía en AccuMark: si al abrirlo allí falta algo, avisa."));
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        bar.Children.Add(PrimaryBtn("Exportar…", () =>
        {
            ok = true;
            w.Close();
        }));
        bar.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(14, 5, 14, 5) });
        panel.Children.Add(bar);
        w.Content = new Border { Padding = new Thickness(18), Child = panel };
        return (w, () => ok ? (new DxfOptions(astm.IsChecked == true ? DxfFlavor.Astm : DxfFlavor.Aama, all.IsChecked == true, name.Text.Trim().Length > 0 ? name.Text.Trim() : "Modelo"), rules.IsChecked == true) : (null, false));
    }

    /// <summary>«Imprimir y plotter» (0.41): el patrón, o la marcada si estás en Marcada.</summary>
    private PlotWindow NewPlotWindow(bool sheets)
    {
        var doc = editor.Document;
        var stacked = doc.PiecesOnTable.Select(p => (p.Id, At: Surface.StackPointOf(p.Id))).Where(x => x.At is not null).ToDictionary(x => x.Id, x => x.At!.Value);
        var name = doc.Model.Reference.Length > 0 ? doc.Model.Reference : filePath is not null ? Path.GetFileNameWithoutExtension(filePath) : markerMode ? "Marcada" : "Patrón";
        if (markerMode && doc.MarkerKeys.Count > 1) name += " " + doc.NameOf(doc.Marker.Key);
        return new PlotWindow(doc, markerMode, sheets, settings.PiecePlot ?? PiecePlot.Default, settings.MarkerPlot ?? MarkerPlot.Default, settings.PlotPaper ?? PlotPaper.Default, stacked, SafeName(name),
            (pieces, marker, paper) =>
            {
                (settings.PiecePlot, settings.MarkerPlot, settings.PlotPaper) = (pieces.Normalized(), marker.Normalized(), paper);
                // Si en la pantalla se lee lo mismo que en el papel, se pone al día.
                MarkerArea.Paper = settings.MarkerPlot;
                MarkerArea.InvalidateVisual();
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

using GebeCAD.Core.Digitizing;

namespace GebeCAD.App;

/// <summary>0.50: digitalizar una foto del patrón de papel y dejarla debajo para calcar.</summary>
public partial class MainWindow
{
    private DigitizeWindow NewDigitizeWindow() => new(editor.Document, c => editor.TryExecute(c)) { Owner = this };

    private void OpenDigitize()
    {
        var window = NewDigitizeWindow();
        window.ShowDialog();
        AfterDigitizing(window);
    }

    private void AfterDigitizing(DigitizeWindow window)
    {
        if (window.Done is not { } done) return;
        if (window.Backdrops.Count > 0) Surface.AddBackdrops(window.Backdrops);
        Surface.FitToDocument();
        CommandStateChanged?.Invoke();
        ShowResult(done);
    }

    private void ToggleBackdrops()
    {
        if (!Surface.HasBackdrops)
        {
            ShowMessage("No hay ninguna foto. Se pone con Archivo › Digitalizar foto; no se guarda con el patrón.");
            return;
        }
        Surface.ShowBackdrops = !Surface.ShowBackdrops;
        Surface.InvalidateVisual();
    }
}

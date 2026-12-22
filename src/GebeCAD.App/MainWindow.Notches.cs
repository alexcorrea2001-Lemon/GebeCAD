using GebeCAD.Core.Commands;

namespace GebeCAD.App;

/// <summary>Tabla de piquetes (0.29).</summary>
public partial class MainWindow
{
    private void EditNotchTable()
    {
        var window = new NotchTableWindow(editor.Document.NotchTypes) { Owner = this };
        if (window.ShowDialog() != true) return;
        Run(new SetNotchTypesCommand(window.Types));
        if (window.UseForNew)
        {
            settings.NotchTable = window.Types.Select(t => t.Clean.ToText()).ToArray();
            settings.Save();
        }
        // La lista de números de la herramienta de piquete.
        BuildToolInputs(tools[currentTool].Inputs);
    }
}

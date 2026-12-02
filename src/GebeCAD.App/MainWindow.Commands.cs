using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>
/// Despacho único de comandos: la cinta, la barra rápida, el buscador y las teclas llaman a
/// <see cref="Execute"/> con el identificador del catálogo (<see cref="CommandCatalog"/>).
/// </summary>
public partial class MainWindow
{
    /// <summary>Cambió la herramienta activa, el modo o un interruptor (para marcar botones).</summary>
    internal event Action? CommandStateChanged;

    private Dictionary<Key, string>? letterKeys;

    /// <summary>Teclas de una letra del catálogo (herramientas e interruptores).</summary>
    private Dictionary<Key, string> LetterKeys => letterKeys ??= CommandCatalog.All
        .Where(c => c.Kind != UiCommandKind.Action && c.Key is { Length: 1 } k && char.IsAsciiLetterUpper(k[0]))
        .ToDictionary(c => Enum.Parse<Key>(c.Key!), c => c.Id);

    internal void Execute(string id)
    {
        if (CommandCatalog.Find(id) is not { } command) return;
        if (command.Kind == UiCommandKind.Tool)
        {
            if (markerMode) PatternModeButton.IsChecked = true;
            ActivateTool(id);
            Surface.Focus();
            return;
        }
        switch (id)
        {
            case "new": ApplicationCommands.New.Execute(null, this); break;
            case "open": ApplicationCommands.Open.Execute(null, this); break;
            case "save": ApplicationCommands.Save.Execute(null, this); break;
            case "saveAs": ApplicationCommands.SaveAs.Execute(null, this); break;
            case "settings": Settings_Click(this, new RoutedEventArgs()); break;
            case "exit": Close(); break;
            case "undo": ApplicationCommands.Undo.Execute(null, this); break;
            case "redo": ApplicationCommands.Redo.Execute(null, this); break;
            case "delete": ApplicationCommands.Delete.Execute(null, this); break;
            case "sizes": Sizes_Click(this, new RoutedEventArgs()); break;
            case "fit": Fit_Click(this, new RoutedEventArgs()); break;
            case "zoomIn": ZoomActive(1.25); break;
            case "zoomOut": ZoomActive(1 / 1.25); break;
            case "search": OpenCommandPalette(); break;
            case "shortcuts": new ShortcutsWindow { Owner = this }.ShowDialog(); break;
            case "update": Update_Click(this, new RoutedEventArgs()); break;
            case "about": About_Click(this, new RoutedEventArgs()); break;
            case "showGrading": GradingToggle.IsChecked = GradingToggle.IsChecked != true; break;
            case "showGrid":
                settings.ShowGrid = !settings.ShowGrid;
                settings.Save();
                Surface.ShowGrid = settings.ShowGrid;
                Surface.InvalidateVisual();
                break;
            case "showPointNames":
                settings.ShowPointNames = !settings.ShowPointNames;
                settings.Save();
                Surface.ShowPointNames = settings.ShowPointNames;
                Surface.InvalidateVisual();
                break;
        }
        CommandStateChanged?.Invoke();
    }

    /// <summary>Herramienta activa (en modo Patrón) o interruptor encendido.</summary>
    internal bool IsChecked(string id) => id switch
    {
        "showGrading" => GradingToggle.IsChecked == true,
        "showGrid" => settings.ShowGrid,
        "showPointNames" => settings.ShowPointNames,
        _ => !markerMode && id == currentTool,
    };

    /// <summary>Activa una herramienta del lienzo y avisa a la cinta y a la barra rápida.</summary>
    private void ActivateTool(string key)
    {
        if (!tools.ContainsKey(key)) return;
        if (key != currentTool)
        {
            tools[currentTool].Cancel();
            currentTool = key;
            Surface.Tool = tools[key];
            MessageText.Text = "";
            BuildToolInputs(tools[key].Inputs);
            UpdatePanels();
            UpdateHint();
            Surface.InvalidateVisual();
        }
        SyncToolButtons();
        CommandStateChanged?.Invoke();
    }

    private bool syncingButtons;

    private void SyncToolButtons()
    {
        syncingButtons = true;
        try
        {
            foreach (var b in ToolButtons()) b.IsChecked = (string?)b.Tag == currentTool;
        }
        finally
        {
            syncingButtons = false;
        }
    }
}

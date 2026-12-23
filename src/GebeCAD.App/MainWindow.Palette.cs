using System.Windows.Input;
using GebeCAD.App.Chrome;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>Buscar comando (Ctrl+K).</summary>
    public static readonly RoutedCommand SearchCommand = new("Buscar", typeof(MainWindow));

    private CommandPalette? palette;

    private CommandPalette Palette => palette ??= new CommandPalette(CanvasArea, Execute)
    {
        Among = () => markerMode ? [.. MarkerCatalog.All, .. CommandCatalog.All] : CommandCatalog.All,
    };

    private void OpenCommandPalette() => Palette.Open();

    private void Search_Executed(object? sender, ExecutedRoutedEventArgs e) => Execute("search");
}

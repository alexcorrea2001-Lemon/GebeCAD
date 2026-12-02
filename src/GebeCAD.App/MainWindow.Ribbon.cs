using System.IO;
using System.Windows;
using GebeCAD.App.Chrome;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>Cinta por tareas, panel de Archivo y archivos recientes.</summary>
public partial class MainWindow
{
    private Ribbon ribbon = null!;
    private FilePanel filePanel = null!;

    private void BuildRibbon()
    {
        filePanel = new FilePanel(Execute, () => settings.RecentFiles ?? [], OpenRecent);
        ribbon = new Ribbon(IsChecked, Execute, AddToQuickBar, target => filePanel.Show(target));
        if (settings.RibbonTab is { } tab) ribbon.SelectedTab = tab;
        ribbon.TabChanged += t =>
        {
            settings.RibbonTab = t;
            settings.Save();
        };
        RibbonTabsHost.Content = ribbon.TabsBar;
        RibbonBodyHost.Content = ribbon.Body;
        CommandStateChanged += ribbon.Refresh;
    }

    /// <summary>Se completa con la barra rápida.</summary>
    private void AddToQuickBar(string id)
    {
    }

    private void AddRecent(string path)
    {
        if (smokeTest) return;
        settings.RecentFiles = RecentFiles.Add(settings.RecentFiles, path);
        settings.Save();
    }

    private void OpenRecent(string path)
    {
        if (!File.Exists(path))
        {
            ShowError($"No se encuentra «{Path.GetFileName(path)}». Puede que se haya movido o borrado; lo quito de la lista de recientes.\n\n{path}");
            settings.RecentFiles = RecentFiles.Remove(settings.RecentFiles, path);
            settings.Save();
            return;
        }
        if (!ConfirmDiscardChanges()) return;
        OpenFile(path);
    }
}

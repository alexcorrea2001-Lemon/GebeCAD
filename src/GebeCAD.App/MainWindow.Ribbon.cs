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
        ribbon = new Ribbon(IsChecked, Execute, AddToQuickBar, target => filePanel.Show(target)) { IsEnabled = CanRun };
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

    /// <summary>
    /// Si las pestañas no caben junto al selector de modo y los iconos rápidos, se ocultan los iconos
    /// (todos están también en la cinta): las pestañas tienen prioridad.
    /// </summary>
    private void RibbonBorder_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (ribbon is null) return;
        // Con la ventana estrecha las pestañas se juntan un poco, para que quepan todas.
        var side = RibbonBorder.ActualWidth < 980 ? 7 : 11;
        foreach (var tab in ribbon.TabsBar.Children.OfType<System.Windows.Controls.Control>().Skip(1)) tab.Padding = new Thickness(side, 4, side, 5);
        QuickIcons.Visibility = Visibility.Visible;
        var right = (FrameworkElement)QuickIcons.Parent;
        ribbon.TabsBar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        right.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var available = RibbonBorder.ActualWidth - RibbonBorder.Padding.Left - RibbonBorder.Padding.Right;
        if (ribbon.TabsBar.DesiredSize.Width + right.DesiredSize.Width + 8 > available)
            QuickIcons.Visibility = Visibility.Collapsed;
    }

    private QuickBarView quickBar = null!;

    private void BuildQuickBar()
    {
        quickBar = new QuickBarView(QuickBarPanel, IsChecked, Execute, CustomizeQuickBar,
            section => settings.CollapsedSections.Contains(section),
            (section, folded) =>
            {
                settings.CollapsedSections = folded ? [.. settings.CollapsedSections.Append(section).Distinct()] : settings.CollapsedSections.Where(x => x != section).ToArray();
                if (!smokeTest) settings.Save();
            });
        quickBar.SetCommands(QuickBar.Normalize(settings.QuickBar));
        quickBar.Changed += ids =>
        {
            settings.QuickBar = ids;
            if (!smokeTest) settings.Save();
        };
        SetRailCollapsed(settings.RailCollapsed);
        CommandStateChanged += quickBar.Refresh;
    }

    private void CustomizeRail_Click(object? sender, RoutedEventArgs e) => CustomizeQuickBar();

    /// <summary>Abre «Personalizar barra rápida» y guarda la lista si el usuario acepta.</summary>
    private void CustomizeQuickBar()
    {
        var dialog = new Chrome.QuickBarDialog(this, quickBar.Ids);
        if (dialog.ShowDialog() == true && dialog.Result is { } ids) quickBar.Replace(ids);
    }

    private void AddToQuickBar(string id)
    {
        quickBar.Add(id);
        ShowResult($"«{CommandCatalog.Find(id)?.Name}» está ahora en la barra rápida.");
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

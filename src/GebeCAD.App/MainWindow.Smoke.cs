using System.IO;
using System.Windows;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la interfaz nueva (cinta, barra rápida, buscador, pop-up).</summary>
public partial class MainWindow
{
    internal void RunUiSmokeTest(string? shots)
    {
        string? Shot(string name) => shots is null ? null : Path.Combine(shots, name);

        // Teclas del catálogo: M es Rectángulo y X es Mover (como en AccuMark).
        Execute("select");
        if (!LetterKeys.TryGetValue(System.Windows.Input.Key.M, out var m) || m != "rectangle")
            throw new InvalidOperationException("La tecla M no es Rectángulo.");
        if (!LetterKeys.TryGetValue(System.Windows.Input.Key.X, out var x) || x != "move")
            throw new InvalidOperationException("La tecla X no es Mover.");
        if (LetterKeys.ContainsKey(System.Windows.Input.Key.R))
            throw new InvalidOperationException("La tecla R no debe tener herramienta en el patrón.");

        SaveDialogScreenshot(new ShortcutsWindow { Owner = this }, Shot("atajos.png"));
        Execute("select");

        // Ratón: el clic actúa al soltar; los dos botones a la vez piden los valores exactos sin crear nada.
        void Click(System.Windows.Input.MouseButton b, GebeCAD.Core.Geometry.Vec2 at)
        {
            Surface.Simulate(b, true, at);
            Surface.Simulate(b, false, at);
        }
        var a = new GebeCAD.Core.Geometry.Vec2(Surface.ActualWidth - 60, 40);
        Execute("point");
        var points = editor.Document.Points.Count;
        Surface.Simulate(System.Windows.Input.MouseButton.Left, true, a);
        if (editor.Document.Points.Count != points) throw new InvalidOperationException("El punto se creó al pulsar, no al soltar.");
        Surface.Simulate(System.Windows.Input.MouseButton.Left, false, a);
        if (editor.Document.Points.Count != points + 1) throw new InvalidOperationException("El clic no creó el punto.");
        var requests = popupRequests;
        Surface.Simulate(System.Windows.Input.MouseButton.Left, true, a + new GebeCAD.Core.Geometry.Vec2(-30, 30));
        Surface.Simulate(System.Windows.Input.MouseButton.Right, true, a + new GebeCAD.Core.Geometry.Vec2(-30, 30));
        Surface.Simulate(System.Windows.Input.MouseButton.Left, false, a + new GebeCAD.Core.Geometry.Vec2(-30, 30));
        Surface.Simulate(System.Windows.Input.MouseButton.Right, false, a + new GebeCAD.Core.Geometry.Vec2(-30, 30));
        if (popupRequests != requests + 1 || editor.Document.Points.Count != points + 1)
            throw new InvalidOperationException("El doble botón no pidió los valores exactos o creó un punto.");
        Execute("curve");
        var lines = editor.Document.Lines.Count;
        Click(System.Windows.Input.MouseButton.Left, a + new GebeCAD.Core.Geometry.Vec2(-50, 60));
        Click(System.Windows.Input.MouseButton.Left, a + new GebeCAD.Core.Geometry.Vec2(-25, 90));
        Click(System.Windows.Input.MouseButton.Left, a + new GebeCAD.Core.Geometry.Vec2(0, 70));
        Click(System.Windows.Input.MouseButton.Right, a + new GebeCAD.Core.Geometry.Vec2(0, 70));
        if (editor.Document.Lines.Count != lines + 1) throw new InvalidOperationException("La curva no se creó con el clic derecho.");
        editor.Undo.Undo();
        editor.Undo.Undo();
        Execute("select");

        // Guía del paso: sin el nombre repetido y con la leyenda adecuada.
        foreach (var c in CommandCatalog.All.Where(c => c.Kind == UiCommandKind.Tool))
        {
            Execute(c.Id);
            if (string.IsNullOrWhiteSpace(guide.StepText)) throw new InvalidOperationException($"La guía está vacía en «{c.Id}».");
        }
        Execute("parallel");
        if (guide.StepText != "Haz clic en la línea o curva") throw new InvalidOperationException($"Guía inesperada: «{guide.StepText}».");
        Execute("select");

        // Buscador: «costu» → Margen de costura; Intro lo activa.
        Execute("search");
        UpdateLayout();
        if (!Palette.IsOpen) throw new InvalidOperationException("El buscador no se abrió.");
        Palette.Query = "costu";
        if (Palette.Results.Count == 0 || Palette.Results[0].Id != "seam") throw new InvalidOperationException("El buscador no encuentra «costu».");
        Palette.RunSelected();
        if (currentTool != "seam" || Palette.IsOpen) throw new InvalidOperationException("Intro en el buscador no activó Margen de costura.");
        Execute("search");
        Palette.Query = "pa";
        UpdateLayout();
        if (Shot("buscador.png") is { } searchShot) SaveElementImage(Palette.Content, searchShot);
        Palette.Close();
        Execute("select");

        // Cinta: cada pestaña, altura máxima, panel de Archivo y ventana estrecha.
        var originalTab = ribbon.SelectedTab;
        foreach (var tab in CommandCatalog.Tabs.Where(t => t != "Archivo"))
        {
            ribbon.SelectedTab = tab;
            UpdateLayout();
            if (RibbonBorder.ActualHeight > 96)
                throw new InvalidOperationException($"La cinta mide {RibbonBorder.ActualHeight:0} px en «{tab}» (máximo 96).");
            if (Shot($"cinta-{tab.ToLowerInvariant()}.png") is { } path) SaveElementImage(RibbonBorder, path);
        }
        Console.WriteLine($"Altura de la cinta: {RibbonBorder.ActualHeight:0} px");
        ribbon.SelectedTab = "Crear";
        Execute("rectangle");
        ribbon.Refresh();

        var realRecent = settings.RecentFiles;
        settings.RecentFiles = [@"C:\Patrones\Camisa\Delantero.gbc", @"C:\Patrones\Camisa\Espalda.gbc", @"D:\Clientes\Falda capa.gbc"];
        filePanel.Show(ribbon.TabsBar.Children[0]);
        UpdateLayout();
        Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        if (!filePanel.IsOpen || filePanel.Content is null) throw new InvalidOperationException("El panel de Archivo no se abrió.");
        if (Shot("archivo.png") is { } filePath) SaveElementImage(filePanel.Content, filePath);
        filePanel.Close();
        settings.RecentFiles = realRecent;

        var width = Width;
        Width = MinWidth;
        UpdateLayout();
        UpdateLayout();
        var lastTab = ribbon.TabsBar.Children[^1];
        var tabEnd = lastTab.TranslatePoint(new Point(lastTab.RenderSize.Width, 0), RibbonBorder).X;
        var rightStart = ((FrameworkElement)QuickIcons.Parent).TranslatePoint(new Point(0, 0), RibbonBorder).X;
        if (tabEnd > rightStart + 1)
            throw new InvalidOperationException($"En ventana estrecha las pestañas quedan tapadas ({tabEnd:0} > {rightStart:0}).");
        if (Shot("cinta-estrecha.png") is { } narrow) SaveScreenshot(narrow);
        Width = width;
        UpdateLayout();
        ribbon.SelectedTab = originalTab;
        Execute("select");

        // Barra rápida: añadir sin repetir, quitar, plegar y desplegar.
        var originalBar = quickBar.Ids.ToArray();
        AddToQuickBar("save");
        AddToQuickBar("save");
        quickBar.Add("showGrading");
        if (quickBar.Ids.Count(i => i == "save") != 1) throw new InvalidOperationException("La barra rápida repite un comando.");
        quickBar.SetCommands(QuickBar.Remove(quickBar.Ids.ToArray(), "measure"));
        if (quickBar.Ids.Contains("measure")) throw new InvalidOperationException("No se quitó «Medir» de la barra rápida.");
        Execute("seam");
        if (Shot("barra-rapida.png") is { } bar) SaveScreenshot(bar);
        SetRailCollapsed(true);
        UpdateLayout();
        if (Shot("barra-rapida-plegada.png") is { } folded) SaveScreenshot(folded);
        SetRailCollapsed(false);
        quickBar.SetCommands(originalBar);
        settings.QuickBar = null;
        Execute("select");
    }
}

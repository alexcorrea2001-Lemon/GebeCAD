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
        // 0.26 nota 8: tabla de tallas con «Añadir talla», que propone la siguiente.
        var sizesWindow = new SizeTableWindow(new GebeCAD.Core.Model.SizeTable(["36", "38", "40", "42", "44"], 2)) { Owner = this };
        sizesWindow.Show();
        sizesWindow.AddSize();
        if (sizesWindow.CurrentNames[^1] != "46") throw new InvalidOperationException($"Tallas: «Añadir talla» propuso «{sizesWindow.CurrentNames[^1]}» en vez de 46.");
        sizesWindow.Close();
        SaveDialogScreenshot(new SizeTableWindow(editor.Document.Sizes) { Owner = this }, Shot("tallas.png"));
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
        if (editor.Document.Lines.Count != lines || menuItems.Count == 0 || menuItems[0].Id != "ok") throw new InvalidOperationException("El botón derecho no abrió su menú con Aceptar.");
        RunCanvasMenu("ok");
        if (editor.Document.Lines.Count != lines + 1) throw new InvalidOperationException("La curva no se creó con Aceptar del botón derecho.");
        editor.Undo.Undo();
        editor.Undo.Undo();
        Execute("select");

        // Valores exactos: Punto en línea sobre la línea de abajo, desde «Fin», al 25 %.
        var bottom = editor.Document.Lines.First(l =>
        {
            var v = editor.Document.LineVertices(l);
            return v.Count == 2 && Math.Abs(v[0].Y) < 1e-6 && Math.Abs(v[1].Y) < 1e-6 && Math.Abs(Math.Abs(v[0].X - v[1].X) - 200) < 1e-6;
        });
        var ends = editor.Document.LineVertices(bottom);
        var overLine = Surface.View.WorldToScreen(new GebeCAD.Core.Geometry.Vec2(60, 0));
        Execute("pointOnLine");
        OnPopupRequested(overLine, Surface.View.ScreenToWorld(overLine));
        if (!Values.IsOpen) throw new InvalidOperationException("El pop-up no se abrió sobre la línea.");
        Values.SetFromStart(false);
        Values.SetValue(0, "25%");
        UpdateLayout();
        Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        if (Shot("popup.png") is { } popupShot) SaveElementImage(Values.Content!, popupShot);
        if (Shot("popup-flecha.png") is { } arrowShot) SaveScreenshot(arrowShot);
        var before = editor.Document.Points.Count;
        // Un valor imposible (más largo que la línea) no cierra el pop-up: se puede corregir ahí mismo.
        Values.SetValue(0, "500");
        Values.Accept();
        if (!Values.IsOpen || editor.Document.Points.Count != before)
            throw new InvalidOperationException("Con un valor imposible el pop-up se cerró o creó algo.");
        Values.SetValue(0, "25%");
        if (!Values.Accept()) throw new InvalidOperationException("El pop-up no aceptó «25%».");
        var expected = ends[1] + (ends[0] - ends[1]) * 0.25;
        var created = editor.Document.Points.Skip(before).SingleOrDefault()
            ?? throw new InvalidOperationException("Aceptar el pop-up no creó el punto.");
        SetValueMode(false);
        if (!created.Position.NearlyEquals(expected)) throw new InvalidOperationException($"Punto en {created.Position}, se esperaba {expected}.");
        editor.Undo.Undo();

        // Rectángulo (0.53): con la esquina ya marcada, el pop-up pide el ancho y el alto y sale desde ella.
        Execute("rectangle");
        var at = Surface.View.WorldToScreen(new GebeCAD.Core.Geometry.Vec2(500, 500));
        var rectangles = editor.Document.Lines.Count;
        tools["rectangle"].OnMouseDown(at, Surface.View.ScreenToWorld(at));
        var beyond = Surface.View.WorldToScreen(new GebeCAD.Core.Geometry.Vec2(560, 580));
        OnPopupRequested(beyond, Surface.View.ScreenToWorld(beyond));
        Values.SetValue(0, "7");
        Values.SetValue(1, "3");
        if (!Values.Accept() || editor.Document.Lines.Count != rectangles + 4 || !editor.Document.Points.Any(p => p.Position.NearlyEquals(new GebeCAD.Core.Geometry.Vec2(570, 530), 1)))
            throw new InvalidOperationException($"Rectángulo con el pop-up: no sale desde la esquina marcada. {MessageText.Text}");
        editor.Undo.Undo();
        SetValueMode(false);

        // Sin campos o fuera de una línea: no se abre y se explica.
        Execute("piece");
        OnPopupRequested(at, Surface.View.ScreenToWorld(at));
        if (Values.IsOpen) throw new InvalidOperationException("El pop-up se abrió en una herramienta sin valores.");
        Execute("pointOnLine");
        OnPopupRequested(new GebeCAD.Core.Geometry.Vec2(Surface.ActualWidth - 5, Surface.ActualHeight - 5), Surface.View.ScreenToWorld(new GebeCAD.Core.Geometry.Vec2(Surface.ActualWidth - 5, Surface.ActualHeight - 5)));
        if (Values.IsOpen) throw new InvalidOperationException("El pop-up se abrió fuera de una línea.");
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

        // Ajustes que cambian interruptores de la cinta: los botones se actualizan al momento.
        var noGrid = settings.Clone();
        noGrid.ShowGrid = !settings.ShowGrid;
        var keep = settings;
        settings = noGrid;
        ApplySettings(settings, Units.Current);
        ribbon.SelectedTab = "Ver";
        if (ribbon.IsMarked("showGrid") != noGrid.ShowGrid) throw new InvalidOperationException("El botón Rejilla no refleja el ajuste.");
        settings = keep;
        ApplySettings(keep, Units.Current);

        // Cinta: cada pestaña, altura máxima, panel de Archivo y ventana estrecha.
        var originalTab = ribbon.SelectedTab;
        foreach (var tab in MenuLayout.Of(MenuStyle.Tabs).Select(t => t.Name))
        {
            ribbon.SelectedTab = tab;
            UpdateLayout();
            if (RibbonBorder.ActualHeight > 118)
                throw new InvalidOperationException($"La cinta mide {RibbonBorder.ActualHeight:0} px en «{tab}» (máximo 118).");
            if (ribbon.ContentWidth > RibbonBorder.ActualWidth + 1)
                throw new InvalidOperationException($"La pestaña «{tab}» no cabe: {ribbon.ContentWidth:0} px de {RibbonBorder.ActualWidth:0}.");
            Console.WriteLine($"Pestaña {tab}: {ribbon.ContentWidth:0} de {RibbonBorder.ActualWidth:0} px, {ribbon.FoldedCount} grupos plegados");
            if (Shot($"cinta-{tab.ToLowerInvariant().Replace(' ', '-')}.png") is { } path) SaveElementImage(RibbonBorder, path);
        }
        Console.WriteLine($"Altura de la cinta: {RibbonBorder.ActualHeight:0} px");

        // La otra forma del menú (0.33): menús que se despliegan y las últimas herramientas debajo.
        var tabsHeight = RibbonBorder.ActualHeight;
        var menusChoice = settings.Clone();
        menusChoice.MenuStyle = MenuStyle.Menus;
        ApplySettings(menusChoice, Units.Current);
        UpdateLayout();
        if (ribbon.Style != MenuStyle.Menus || RibbonBorder.ActualHeight >= tabsHeight) throw new InvalidOperationException("Ajustes no cambió la forma del menú.");
        foreach (var menu in MenuLayout.Of(MenuStyle.Menus).Select(t => t.Name))
        {
            ribbon.OpenMenu(menu);
            UpdateLayout();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            if (ribbon.OpenMenuName != menu || ribbon.MenuContent(menu) is not { ActualHeight: > 40 } content) throw new InvalidOperationException($"El menú «{menu}» no se abrió.");
            if (content.ActualWidth > 960) throw new InvalidOperationException($"El menú «{menu}» es demasiado ancho ({content.ActualWidth:0} px).");
            if (menu is "Línea" or "Pinza" && Shot($"menu-{menu.ToLowerInvariant()}.png") is { } menuShot) SaveElementImage(content, menuShot);
        }
        ribbon.CloseMenu();
        Execute("circle");
        if (ribbon.Recent[0] != "circle" || !ribbon.IsMarked("circle")) throw new InvalidOperationException("La última herramienta usada no sale la primera.");
        UpdateLayout();
        if (Shot("menus-desplegables.png") is { } menusShot) SaveScreenshot(menusShot);
        ApplySettings(settings, Units.Current);
        UpdateLayout();
        if (ribbon.Style != MenuStyle.Tabs) throw new InvalidOperationException("El menú no volvió a las pestañas.");
        ribbon.SelectedTab = "Dibujar";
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
        if (ribbon.ContentWidth > RibbonBorder.ActualWidth + 1) throw new InvalidOperationException("En ventana estrecha la cinta no pliega los grupos que no caben.");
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

        // Personalizar barra: marcar añade al final, subir lo mueve, desmarcar lo quita; Aceptar lo aplica.
        var custom = new Chrome.QuickBarDialog(this, quickBar.Ids);
        custom.Toggle("mirrorPiece");
        if (custom.Bar[^1] != "mirrorPiece") throw new InvalidOperationException("Personalizar: marcar no añade la herramienta al final.");
        custom.Select("mirrorPiece");
        custom.Move(-1);
        if (custom.Bar[^2] != "mirrorPiece") throw new InvalidOperationException("Personalizar: «Subir» no mueve la herramienta.");
        custom.Toggle("mirrorPiece");
        if (custom.Bar.Contains("mirrorPiece")) throw new InvalidOperationException("Personalizar: desmarcar no quita la herramienta.");
        custom.Toggle("rotatePiece");
        SaveDialogScreenshot(custom, Shot("personalizar-barra.png"));
        quickBar.Replace(custom.Bar.ToArray());
        if (!quickBar.Ids.Contains("rotatePiece")) throw new InvalidOperationException("Personalizar: la barra no recibe la lista nueva.");
        quickBar.SetCommands(originalBar);
        settings.QuickBar = null;
        Execute("select");
    }
}

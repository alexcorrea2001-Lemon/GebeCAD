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
        if (MarkerCatalog.Find(id) is not null)
        {
            RunMarker(id);
            return;
        }
        if (CommandCatalog.Find(id) is not { } command) return;
        if (command.Kind == UiCommandKind.Tool)
        {
            if (markerMode) PatternModeButton.IsChecked = true;
            ActivateTool(id);
            if (id == "sizesView") GradingToggle.IsChecked = true;
            NoteUsedTool(id);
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
            case "delete":
                if (CanDelete) Delete_Executed(this, null!);
                else ShowMessage("Primero elige lo que quieres borrar: con Seleccionar, haz clic en ello o arrastra un rectángulo alrededor.");
                break;
            case "clearDimensions":
                if (editor.TryExecute(new GebeCAD.Core.Commands.ClearDimensionsCommand()) is { } noDimensions) ShowMessage(noDimensions);
                break;
            case "gradeRules":
                new GradeRulesWindow(() => editor.Document, c => editor.TryExecute(c)) { Owner = this }.ShowDialog();
                RefreshGradePanels(force: true);
                break;
            case "measureTable": ShowMeasures(); break;
            case "quickGrade": OpenQuickGrade(); break;
            case "nestPieces": OpenNestPieces(); break;
            case "specialSizes": NewSpecialSizesWindow().ShowDialog(); break;
            case "storePiece": StoreSelectedPieces(); break;
            case "zoomPiece": ZoomToPiece(); break;
            case "zoomReal": ZoomReal(); break;
            case "separatePieces": SeparatePieces(); break;
            case "focusPieces": FocusOnChosen(hideOthers: false); break;
            case "onlyPieces": FocusOnChosen(hideOthers: true); break;
            case "allPieces": SeeAllPieces(); break;
            case "groupPieces": GroupChosen(); break;
            case "ungroupPieces": UngroupChosen(); break;
            case "showLines": ShowHiddenLines(); break;
            case "snapshotPiece": SnapshotChosen(); break;
            case "comparePiece": ComparePieces(); break;
            case "finished": ReviewPieces(); break;
            case "cleanup": CleanUp(); break;
            case "copyPiece": CopyPieces(); break;
            case "pastePiece": PastePieces(); break;
            case "library": OpenLibrary(); break;
            case "digitize": OpenDigitize(); break;
            case "importDxf": ImportDxf(); break;
            case "exportDxf": ExportDxf(); break;
            case "exportPlt": OpenPlot(sheets: false); break;
            case "printScale": OpenPlot(sheets: true); break;
            case "model":
                new ModelWindow(() => editor.Document, c => editor.TryExecute(c), () => NewVariantsWindow().ShowDialog()) { Owner = this }.ShowDialog();
                break;
            case "variants": NewVariantsWindow().ShowDialog(); break;
            case "productionOrder":
                NewOrderWindow().ShowDialog();
                break;
            case "costs":
                NewCostWindow().ShowDialog();
                break;
            case "notchTable": EditNotchTable(); break;
            case "seamTable": EditSeamTable(); break;
            case "colors": EditColors(); break;
            case "phrases": EditPhrases(); break;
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
            case "snapGrid":
                settings.SnapToGrid = !settings.SnapToGrid;
                settings.Save();
                editor.SnapGridMm = settings.SnapToGrid ? settings.GridStepMm : null;
                ShowResult(settings.SnapToGrid ? $"Los puntos caen en la rejilla, cada {Units.Format(settings.GridStepMm)} {Units.Symbol}. La medida se cambia en Ajustes." : "Los puntos ya no se pegan a la rejilla.");
                break;
            case "showRulers":
                settings.ShowRulers = !settings.ShowRulers;
                settings.Save();
                Surface.ShowRulers = settings.ShowRulers;
                UpdateHint();
                Surface.InvalidateVisual();
                break;
            case "showPhoto": ToggleBackdrops(); break;
            case "showPointNames":
                settings.ShowPointNames = !settings.ShowPointNames;
                settings.Save();
                Surface.ShowPointNames = settings.ShowPointNames;
                Surface.InvalidateVisual();
                break;
        }
        CommandStateChanged?.Invoke();
    }

    /// <summary>Ventana del costo (0.40), con la moneda que se usó la última vez o la de Windows.</summary>
    private VariantsWindow NewVariantsWindow() => new(() => editor.Document, c => editor.TryExecute(c)) { Owner = this };

    /// <summary>La orden (0.52). Al hacer las marcadas pasa a Marcada, a la primera.</summary>
    private OrderWindow NewOrderWindow() => new(() => editor.Document, c => editor.TryExecute(c), OrderWindow.OpenWithShell, new OrderLinks(
        () => NewVariantsWindow().ShowDialog(), () => NewModelsWindow().ShowDialog(), () => settings.Fabrics, () =>
        {
            if (!markerMode) MarkerModeButton.IsChecked = true;
            ShowMarkerOf(editor.Document.Marker.Key);
        })) { Owner = this };

    private CostWindow NewCostWindow() => new(() => editor.Document, c => editor.TryExecute(c), OrderWindow.OpenWithShell,
        settings.Currency ?? System.Globalization.CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol, currency =>
        {
            if (settings.Currency == currency) return;
            settings.Currency = currency.Length > 0 ? currency : null;
            if (!smokeTest) settings.Save();
        }) { Owner = this };

    /// <summary>¿Se puede usar ahora? Deshacer y Rehacer solo si hay algo que deshacer o rehacer.</summary>
    internal bool CanRun(string id) => id switch
    {
        "undo" => editor.Undo.CanUndo,
        "redo" => editor.Undo.CanRedo,
        _ => true,
    };

    private Dictionary<string, string>? comboKeys;

    /// <summary>Combinaciones de teclas del catálogo («Ctrl+F9» → Unir líneas).</summary>
    internal Dictionary<string, string> ComboKeys => comboKeys ??= CommandCatalog.All
        .Where(c => c.AltKey is not null)
        .ToDictionary(c => c.AltKey!, c => c.Id);

    /// <summary>Texto de la combinación pulsada, como en el catálogo, o null si la tecla no tiene nombre útil.</summary>
    internal static string? ComboText(Key key, ModifierKeys modifiers)
    {
        string? name = key switch
        {
            >= Key.F1 and <= Key.F12 => key.ToString(),
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => ((char)('0' + (key - Key.NumPad0))).ToString(),
            >= Key.A and <= Key.Z => key.ToString(),
            _ => null,
        };
        if (name is null || modifiers == ModifierKeys.None) return null;
        return Shortcut.Format(modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt), name);
    }

    /// <summary>Herramienta activa (en modo Patrón) o interruptor encendido.</summary>
    internal bool IsChecked(string id) => id switch
    {
        "showGrading" => GradingToggle.IsChecked == true,
        "showGrid" => settings.ShowGrid,
        "snapGrid" => settings.SnapToGrid,
        "showRulers" => settings.ShowRulers,
        "showPhoto" => Surface is { HasBackdrops: true, ShowBackdrops: true },
        "showPointNames" => settings.ShowPointNames,
        "mkFlaw" => MarkerArea.DrawingFlaw,
        "mkSlideOnDrop" => MarkerArea.AutoBump,
        "mkOnlyMarks" => MarkerArea.OnlyMarks,
        "mkOverride" => MarkerArea.Override,
        "mkMeasure" => MarkerArea.Measuring,
        "mkGuideAcross" => MarkerArea.PlacingGuide == GebeCAD.Core.Markers.GuideKind.Across,
        "mkGuideAlong" => MarkerArea.PlacingGuide == GebeCAD.Core.Markers.GuideKind.Along,
        "mkGuideFree" => MarkerArea.PlacingGuide == GebeCAD.Core.Markers.GuideKind.Free,
        "mkLabelsBasic" => MarkerArea.Labels == Drawing.MarkerLabels.Basic,
        "mkLabelsPaper" => MarkerArea.Labels == Drawing.MarkerLabels.AsPaper,
        "mkLabelsNone" => MarkerArea.Labels == Drawing.MarkerLabels.None,
        _ => !markerMode && id == currentTool,
    };

    /// <summary>Activa una herramienta del lienzo y avisa a la cinta y a la barra rápida.</summary>
    private void ActivateTool(string key)
    {
        if (!tools.ContainsKey(key)) return;
        if (key != currentTool || Surface.Tool is null)
        {
            tools[currentTool].Leave();
            ResetPointMode();
            Unpin();
            (currentTool, clicksInTool) = (key, 0);
            Surface.Tool = tools[key];
            MessageText.Text = "";
            toast.Hide();
            BuildToolInputs(tools[key].Inputs);
            UpdatePanels();
            UpdateHint();
            Surface.InvalidateVisual();
        }
        CommandStateChanged?.Invoke();
    }
}

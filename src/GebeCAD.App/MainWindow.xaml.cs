using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GebeCAD.App.Chrome;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using Microsoft.Win32;

namespace GebeCAD.App;

public partial class MainWindow : Window
{
    private const string FileFilter = "Proyectos GEBECAD (*.gbc)|*.gbc";

    private readonly Editor editor = new();
    private readonly Dictionary<string, ITool> tools;
    private string currentTool = "select";
    private string? filePath;
    private bool skipClosePrompt;

    private UiSettings settings = UiSettings.Load();
    private readonly bool smokeTest;
    private readonly RecoveryStore recovery = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GebeCAD", "recuperacion"),
        $"sesion-{Environment.ProcessId}-{DateTime.UtcNow:yyyyMMddHHmmss}");
    private readonly System.Windows.Threading.DispatcherTimer autosaveTimer = new();

    /// <summary>Abrir Ajustes (Ctrl+,).</summary>
    public static readonly RoutedCommand SettingsCommand = new("Ajustes", typeof(MainWindow));

    public MainWindow(string? fileToOpen = null, bool smokeTest = false)
    {
        this.smokeTest = smokeTest;
        InitializeComponent();

        tools = new()
        {
            ["select"] = new SelectTool(editor, () => Surface.View),
            ["point"] = new PointTool(editor, () => Surface.View, ShowMessage, ShowResult, mark: false),
            ["line"] = new LineTool(editor, () => Surface.View, ShowMessage),
            ["move"] = new MoveTool(editor, () => Surface.View, ShowMessage),
            ["pointOnLine"] = new PointOnLineTool(editor, () => Surface.View, ShowMessage),
            ["intersection"] = new IntersectionTool(editor, () => Surface.View, ShowMessage),
            ["curve"] = new CurveTool(editor, () => Surface.View, ShowMessage),
            ["rectangle"] = new RectangleTool(editor, () => Surface.View, ShowMessage),
            ["parallel"] = new ParallelTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["perpendicular"] = new PerpendicularTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["offsetLine"] = new OffsetLineTool(editor, () => Surface.View, ShowMessage),
            ["curve2"] = new Curve2PointsTool(editor, () => Surface.View, ShowMessage),
            ["dartFromMarks"] = new DartFromMarksTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["copyDart"] = new CopyDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["dartCap"] = new DartCapTool(editor, () => Surface.View, ShowMessage),
            ["removeDart"] = new RemoveDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["diamondDart"] = new DiamondDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["dartSeries"] = new DartSeriesTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["perimeter"] = new PerimeterTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["perimeter2"] = new Perimeter2Tool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["notchGaps"] = new NotchGapsTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["compareSeams"] = new CompareSeamsTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["walk"] = new WalkTool(editor, () => Surface.View, ShowMessage),
            ["matchEdges"] = new MatchEdgeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["arc"] = new ArcTool(editor, () => Surface.View, ShowMessage),
            ["matchLine"] = new MatchLineTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["measure"] = new MeasureTool(editor, () => Surface.View, ShowResult, ShowMessage),
            ["measurePieces"] = new MeasurePiecesTool(editor, ShowResult, ShowMessage),
            ["measureLines"] = new MeasureLinesTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["piece"] = new PieceTool(editor, () => Surface.View, ShowMessage, () => settings.DefaultSeamMm),
            ["seam"] = new SeamTool(editor, () => Surface.View, ShowMessage),
            ["notch"] = new NotchTool(editor, () => Surface.View, ShowMessage),
            ["notchCross"] = new NotchCrossTool(editor, () => Surface.View, ShowMessage),
            ["drillRow"] = new DrillRowTool(editor, () => Surface.View, ShowMessage),
            ["markPoint"] = new PointTool(editor, () => Surface.View, ShowMessage, ShowResult, mark: true),
            ["spreadPoints"] = new SpreadTool(editor, () => Surface.View, ShowMessage),
            ["grain"] = new GrainTool(editor, () => Surface.View, ShowMessage),
            ["biasGrain"] = new BiasGrainTool(editor, ShowMessage),
            ["drill"] = new DrillTool(editor, () => Surface.View, ShowMessage),
            ["annotation"] = new AnnotationTool(editor, () => Surface.View, ShowMessage, () => settings.TextPhrases),
            ["textOnLine"] = new TextOnLineTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.TextPhrases),
            ["dart"] = new DartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["transferDart"] = new TransferDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["spreadDart"] = new SpreadDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["combineDart"] = new CombineDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["dartFullness"] = new DartFullnessTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["equalDart"] = new EqualDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["foldDart"] = new FoldDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["adjustDart"] = new AdjustDartTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["pleat"] = new PleatTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["gather"] = new GatherTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["ease"] = new EaseTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["slash"] = new SlashTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["fullness"] = new FullnessTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["hole"] = new HoleTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["seamCorner"] = new SeamCornerTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["seamSwap"] = new SeamSwapTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["seamView"] = new SeamViewTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["seamSpan"] = new SeamSpanTool(editor, () => Surface.View, ShowMessage),
            ["pointInfo"] = new PointInfoTool(editor, () => Surface.View, ShowMessage, ShowResult, Reveal),
            ["lineInfo"] = new LineInfoTool(editor, () => Surface.View, ShowMessage, ShowResult, Reveal),
            ["pieceInfo"] = new PieceInfoTool(editor, () => Surface.View, ShowMessage, ShowResult, Reveal),
            ["copyPointNumbers"] = new CopyPointNumbersTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["showInfo"] = new ShowInfoTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["measureAngle"] = new MeasureAngleTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["measureSizes"] = new MeasureSizesTool(editor, () => Surface.View, ShowMessage, ShowResult, ShowLineSizes),
            ["alterPoints"] = new AlterationTool(editor, () => Surface.View, ShowMessage, ShowResult, () => BuildToolInputs(tools![currentTool].Inputs)),
            ["sizesView"] = new SizesViewTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["copyGrade"] = new CopyGradeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["sizePiece"] = new SizePieceTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["moveSize"] = new MoveSizeTool(editor, () => Surface.View, ShowMessage, ShowResult, () => GradingToggle.IsChecked = true, () => Surface.SizesShown(), id => Surface.StackPointOf(id)),
            ["turnGrade"] = new TurnGradeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["addGradePoint"] = new AddGradePointTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["saveRules"] = new SaveRulesTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["matchGrade"] = new MatchGradeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["keepAngle"] = new KeepAngleTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["parallelGrade"] = new ParallelGradeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["alongGrade"] = new AlongGradeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["contourGrade"] = new ContourGradeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["offsetGrade"] = new OffsetGradeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["offsetUneven"] = new OffsetUnevenTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["blend"] = new BlendTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["tangent"] = new TangentTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["circle"] = new CircleTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["setRotate"] = new SetRotateTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["clipLine"] = new ClipLineTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["replaceLine"] = new ReplaceLineTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["roundCorner"] = new RoundCornerTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["lineName"] = new LineNameTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["copyLineNames"] = new CopyLineNamesTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["smoothLine"] = new RangeTool(editor, () => Surface.View, ShowMessage, ShowResult, flatten: false),
            ["flattenLine"] = new RangeTool(editor, () => Surface.View, ShowMessage, ShowResult, flatten: true),
            ["moveParallel"] = new MoveParallelTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["moveLine"] = new ShiftLineTool(editor, () => Surface.View, ShowMessage, ShowResult, copy: false),
            ["copyLine"] = new ShiftLineTool(editor, () => Surface.View, ShowMessage, ShowResult, copy: true),
            ["rotateLine"] = new RotateLineTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["makeParallel"] = new MakeParallelTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["mirrorLine"] = new MirrorLineTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["changeLength"] = new ChangeLengthTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["splitLine"] = new SplitLineTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["joinLines"] = new JoinLinesTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["addPoint"] = new AddPointTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["removePoint"] = new LinePointTool(editor, () => Surface.View, ShowMessage, ShowResult, toggle: false),
            ["toggleCorner"] = new LinePointTool(editor, () => Surface.View, ShowMessage, ShowResult, toggle: true),
            ["reducePoints"] = new ReducePointsTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["movePoints"] = new MovePointsTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["alignPoints"] = new AlignPointsTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["trace"] = new TraceTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["unfold"] = new MirroredPieceTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["mirrorPiece"] = new MirrorPieceTool(editor, () => Surface.View, ShowMessage),
            ["cutPiece"] = new SplitPieceTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["joinPieces"] = new JoinPieceTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["pieceSize"] = new PieceSizeTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["facing"] = new FacingTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["extractPiece"] = new ExtractPieceTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["foldLine"] = new FoldLineTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["foldLines"] = new FoldLinesTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["foldPoints"] = new FoldPointsTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["foldEdge"] = new FoldEdgeTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["foldDartView"] = new FoldDartViewTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["foldPleat"] = new FoldPleatTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["unfoldView"] = new UnfoldViewTool(editor, () => Surface.View, ShowMessage, ShowResult, false),
            ["unfoldKeep"] = new UnfoldViewTool(editor, () => Surface.View, ShowMessage, ShowResult, true),
            ["foldPiece"] = new FoldPieceTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["shrinkPiece"] = new ShrinkPieceTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["movePiece"] = new MovePieceTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["rotatePiece"] = new RotatePieceTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["flipPiece"] = new FlipPieceTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["placePiece"] = new PlacePieceTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["positions"] = new PositionsTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["anchorPiece"] = new AnchorPieceTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["alignGrain"] = new AlignGrainTool(editor, ShowMessage),
            ["reshapeCurve"] = new ReshapeCurveTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["armholeSleeve"] = new ArmholeSleeveTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["strip"] = new StripTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["fusible"] = new FusibleTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["baseSleeve"] = new BaseSleeveTool(editor, () => Surface.View, ShowMessage, ShowResult, () => settings.DefaultSeamMm),
            ["walkSeveral"] = new WalkSeveralTool(editor, () => Surface.View, ShowMessage, ShowResult),
            ["hideLines"] = new HideLinesTool(editor, () => Surface.View, ShowMessage),
            ["takeMeasure"] = new TakeMeasureTool(editor, () => Surface.View, ShowMessage, ShowResult, () => { if (currentTool == "takeMeasure") BuildToolInputs(tools![currentTool].Inputs); }, () => { if (nowDoing.Length == 0) ShowMeasures(); }),
        };
        if (smokeTest) RememberBlankInputs();
        var sizesView = (SizesViewTool)tools["sizesView"];
        Surface.SizesShown = () => sizesView.Chosen;
        Surface.StackPointOf = sizesView.StackOf;
        var showInfo = (ShowInfoTool)tools["showInfo"];
        Surface.InfoShown = () => showInfo.Chosen;

        BuildRibbon();
        BuildQuickBar();

        Surface.Editor = editor;
        MarkerArea.Editor = editor;
        MarkerArea.Report += ShowMessage;
        MarkerArea.Done += ShowResult;
        BuildMarkerBar();
        MarkerArea.StateChanged += () =>
        {
            QueueMarkerPanel();
            UpdateHint();
        };
        MarkerArea.CursorMoved += w => CursorText.Text = $"X: {Units.Format(w.X)}  Y: {Units.Format(w.Y)} {Units.Symbol}";
        Surface.CursorMoved += w => CursorText.Text = $"X: {Units.Format(w.X)}  Y: {Units.Format(w.Y)} {Units.Symbol}";
        // Modo claro u oscuro: el lienzo y la marcada se vuelven a dibujar con sus colores.
        Chrome.ThemeManager.Changed += OnThemeChanged;
        Closed += (_, _) => Chrome.ThemeManager.Changed -= OnThemeChanged;
        Surface.ViewChanged += UpdateZoomText;
        Surface.ToolStateChanged += UpdateHint;
        // Después de lo que diga la herramienta, para que no lo tape.
        editor.MirrorLost += names => Dispatcher.BeginInvoke(() => ShowMessage($"{string.Join(", ", names.Select(n => $"«{n}»"))} ya no es simétrica: se ha quedado sin el lomo y solo saldría la mitad."));
        Surface.ActionStarting += toast.Hide;
        ((System.Windows.Controls.Grid)Surface.Parent).Children.Add(viewBadge);
        ((System.Windows.Controls.Grid)Surface.Parent).Children.Add(toast);
        Surface.PopupRequested += OnPopupRequested;
        SetupCanvas();
        editor.Changed += OnEditorChanged;
        editor.Reset(new PatternDocument(settings.DefaultSizeTable, settings.DefaultNotchTypes, settings.DefaultSeamTable));

        autosaveTimer.Tick += (_, _) => WriteRecoveryCopy();
        ApplySettings(settings, LengthUnit.Cm);

        ActivateTool("select");
        OnEditorChanged();

        if (!smokeTest) Loaded += async (_, _) => await OnFirstLoadedAsync(fileToOpen);
    }

    // ── Ajustes, copia de recuperación y aviso de actualizaciones ───────

    private async Task OnFirstLoadedAsync(string? fileToOpen)
    {
        if (fileToOpen is not null) OpenFile(fileToOpen);
        else OfferRecovery();
        if (settings.CheckUpdatesOnStart && await Update.UpdateService.CheckQuietlyAsync() is { } newer)
            ShowResult($"Hay una versión nueva ({newer}). Instálala en Ajustes → Actualizaciones.");
    }

    /// <summary>Si la última vez GEBECAD se cerró mal y dejó trabajo sin guardar, ofrece recuperarlo.</summary>
    private void OfferRecovery()
    {
        var orphans = recovery.FindOrphans();
        if (orphans.Count == 0) return;
        var latest = orphans[0];
        var name = latest.OriginalPath is null ? "un proyecto sin título" : $"«{Path.GetFileName(latest.OriginalPath)}»";
        // Cerrar la ventana equivale a «Recuperar»: así un descuido nunca borra trabajo.
        var answer = AppDialog.Ask(this, DialogKind.Question, "¿Recuperar el trabajo sin guardar?",
            $"GEBECAD no se cerró correctamente la última vez y hay trabajo sin guardar de {name} " +
            $"({latest.SavedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm}).",
            ["Descartar", "Recuperar"], 1, 1, footnote: "Si eliges «Descartar», esa copia se borrará.");
        if (answer == 1)
        {
            try
            {
                editor.Reset(recovery.Read(latest));
                filePath = null;
                Surface.FitToDocument();
                ShowResult(latest.OriginalPath is null
                    ? "Trabajo recuperado. Guárdalo con Ctrl+S."
                    : $"Trabajo recuperado. Guárdalo con Ctrl+S (el original era {Path.GetFileName(latest.OriginalPath)}).");
                WriteRecoveryCopy(force: true);
            }
            catch (Exception ex) when (ex is GbcFormatException or IOException or UnauthorizedAccessException)
            {
                ShowError($"No se ha podido recuperar el trabajo.\n\n{ex.Message}");
            }
        }
        foreach (var orphan in orphans) recovery.Discard(orphan);
    }

    private void WriteRecoveryCopy(bool force = false)
    {
        if (smokeTest || (!force && !editor.Undo.IsDirty)) return;
        UiSettings.Background.Enqueue("recuperación", recovery.Snapshot(editor.Document, filePath));
    }

    /// <summary>Borra la copia de recuperación (y la que se estuviera guardando).</summary>
    private void ClearRecovery()
    {
        UiSettings.Background.Cancel("recuperación");
        recovery.Clear();
    }

    private void Settings_Click(object? sender, RoutedEventArgs e) => OpenSettings(SettingsPage.Look);

    /// <summary>Abre Ajustes en ese apartado. Con <paramref name="look"/>, busca ya si hay una versión nueva.</summary>
    private void OpenSettings(SettingsPage page, bool look = false)
    {
        var dialog = new SettingsWindow(settings, page) { Owner = this };
        if (look) dialog.Loaded += async (_, _) => await dialog.LookForUpdate();
        dialog.ShowDialog();
        if (!dialog.Saved) return;
        var oldUnit = Units.Current;
        settings = dialog.Result;
        settings.Save();
        ApplySettings(settings, oldUnit);
        if (dialog.InstallAfter) Update_Click(this, new RoutedEventArgs());
        else ShowResult("Ajustes guardados.");
    }

    private void ApplySettings(UiSettings s, LengthUnit oldUnit)
    {
        var newUnit = LengthUnit.FromCode(s.Unit);
        Units.Current = newUnit;
        if (newUnit != oldUnit) ConvertToolInputs(oldUnit, newUnit);
        ApplyUnitLabels(this);
        BuildToolInputs(tools[currentTool].Inputs);

        if (!smokeTest && (Chrome.ThemeManager.Choice != s.Theme || Chrome.ThemeManager.Accent != s.Accent)) Chrome.ThemeManager.Apply(s.Theme, s.Accent);
        Surface.ShowGrid = s.ShowGrid;
        Surface.GridStepMm = editor.GridStepMm = s.GridStepMm;
        Surface.ShowRulers = s.ShowRulers;
        editor.SnapGridMm = s.SnapToGrid ? s.GridStepMm : null;
        Surface.ShowPointNames = s.ShowPointNames;
        editor.SnapRadiusPx = s.SnapToPoints ? s.SnapPx : 3;
        ShowColors(s);
        if (!quickBar.Ids.SequenceEqual(GebeCAD.Core.Ui.QuickBar.Normalize(s.QuickBar))) quickBar.SetCommands(GebeCAD.Core.Ui.QuickBar.Normalize(s.QuickBar));
        SetRailCollapsed(s.RailCollapsed);
        if (ribbon.Style != s.MenuStyle) ShowRibbon(s.MenuStyle);

        autosaveTimer.Stop();
        if (s.AutosaveMinutes > 0 && !smokeTest)
        {
            autosaveTimer.Interval = TimeSpan.FromMinutes(s.AutosaveMinutes);
            autosaveTimer.Start();
        }
        else ClearRecovery();

        OnEditorChanged();
        CursorText.Text = $"X: {Units.Format(0)}  Y: {Units.Format(0)} {Units.Symbol}";
        CommandStateChanged?.Invoke();
    }

    /// <summary>Al cambiar de unidad, convierte los valores escritos en los campos de las herramientas.</summary>
    private void ConvertToolInputs(LengthUnit from, LengthUnit to)
    {
        foreach (var inputs in tools.Values.Select(t => t.Inputs).OfType<ToolInputs>())
        {
            for (var i = 0; i < inputs.Values.Length; i++)
            {
                var isLength = inputs.Labels[i].Contains("(cm", StringComparison.Ordinal);
                var isPercent = inputs.Labels[i].Contains('%') && inputs.Option;
                if (isLength && !isPercent && from.TryParse(inputs.Values[i], out var mm)) inputs.Values[i] = to.Format(mm);
            }
        }
    }

    /// <summary>Cambia «(cm)» por la unidad actual en las etiquetas fijas de la ventana.</summary>
    private static void ApplyUnitLabels(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is TextBlock tb && (tb.Text.Contains("(cm)") || tb.Text.Contains("(mm)")))
                tb.Text = tb.Text.Replace("(cm)", $"({Units.Symbol})").Replace("(mm)", $"({Units.Symbol})");
            ApplyUnitLabels(child);
        }
    }

    // ── Estado y paneles ────────────────────────────────────────────────

    private string DocumentName => filePath is null ? "Sin título" : Path.GetFileName(filePath);

    private void OnEditorChanged()
    {
        Title = $"GEBECAD Professional — {DocumentName}{(editor.Undo.IsDirty ? " *" : "")}";
        FileNameText.Text = $"{DocumentName}{(editor.Undo.IsDirty ? " · sin guardar" : " · guardado")}";
        NoteChange();
        var doc = editor.Document;
        EmptyCanvasHint.Visibility = !markerMode && doc.Points.Count == 0 && doc.Lines.Count == 0 && doc.Pieces.Count == 0
            ? Visibility.Visible : Visibility.Collapsed;
        if (markerDoc != doc)
        {
            markerDoc = doc;
            MarkerArea.ResetSelection();
        }
        if (markerMode)
        {
            RefreshMarkerTabs();
            QueueMarkerPanel();
            MarkerArea.InvalidateVisual();
        }
        UpdatePanels();
        RefreshViewBadge();
        CommandStateChanged?.Invoke();
        UpdateHint();
        Surface.InvalidateVisual();
        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdatePanels()
    {
        if (markerMode)
        {
            foreach (var child in ((Panel)MarkerPanel.Parent).Children.OfType<FrameworkElement>())
                child.Visibility = child == MarkerPanel ? Visibility.Visible : Visibility.Collapsed;
            return;
        }
        MarkerPanel.Visibility = Visibility.Collapsed;
        infoPanel?.Refresh();
        EmptyHint.Visibility = Visibility.Visible;

        var point = editor.SelectedPoint;
        PointPropsBox.Visibility = point is null ? Visibility.Collapsed : Visibility.Visible;
        if (point is not null)
        {
            if (!PointName.IsKeyboardFocused) PointName.Text = point.Name;
            PointX.Text = Units.Format(point.Position.X);
            PointY.Text = Units.Format(point.Position.Y);
            ClearError(PointX);
            ClearError(PointY);
        }
        RefreshGradePanels();
        var sizes = editor.Document.Sizes;
        SizesButtonText.Text = $"Base {sizes.BaseName}";
        SizesButton.ToolTip = $"Tallas {string.Join(", ", sizes.Names)} · base {sizes.BaseName}. Pulsa para cambiarlas.";

        var line = editor.SelectedLine;
        LinePropsBox.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
        if (line is not null)
        {
            var names = string.Join(" → ", line.PointIds.Select(id => editor.Document.FindPoint(id)!.Name));
            var kind = line.KindLabel;
            LineInfoText.Text = (line.Name is { } lineName ? $"Nombre: {lineName}\n" : "") + $"{kind}: {names}\nLongitud: {Units.Format(editor.Document.LineLength(line))} {Units.Symbol}";
        }

        var piece = editor.SelectedPiece;
        PiecePropsBox.Visibility = piece is null ? Visibility.Collapsed : Visibility.Visible;
        if (piece is not null)
        {
            if (!PieceName.IsKeyboardFocused) PieceName.Text = piece.Name;
            try
            {
                // Una pieza simétrica (0.49) se mide entera.
                var mirrored = editor.Document.IsMirrored(piece);
                var shown = editor.Document.Whole;
                var sew = shown.PieceSewLine(shown.FindPiece(piece.Id)!);
                var cut = shown.PieceCutLine(shown.FindPiece(piece.Id)!);
                var seams = piece.SeamMm.Distinct().Select(Units.Format);
                PieceInfoText.Text = (mirrored ? "Simétrica: las medidas son de la pieza entera\n" : "") +
                    $"Perímetro de costura: {Units.Format(Polygon.Perimeter(sew))} {Units.Symbol}"
                    + (piece.Darts.Count > 0 ? " (con las patas de las pinzas; por eso puede ser mayor que el de corte)" : "") + "\n" +
                    $"Perímetro de corte: {Units.Format(Polygon.Perimeter(cut))} {Units.Symbol}\n" +
                    $"Área (con margen): {(Math.Abs(Polygon.SignedArea(cut)) / 100).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("es-ES"))} cm²\n" +
                    $"Margen: {string.Join(" / ", seams)} {Units.Symbol}\n" +
                    (piece.Style.Tapers.Count > 0 ? $"En cuña: {piece.Style.Tapers.Count(t => piece.UsesLine(t.LineId))}\n" : "") +
                    (Tools.CornerNames.Summary(editor.Document, piece) is { } corners ? $"Esquinas: {corners}\n" : "") +
                    $"Tramos: {piece.Edges.Count} · Piquetes: {piece.Notches.Count}"
                    + (piece.Drills.Count + piece.Annotations.Count > 0 ? $"\nTaladros: {piece.Drills.Count} · Textos: {piece.Annotations.Count}" : "")
                    + (piece.Darts.Count > 0 ? $"\nPinzas: {piece.Darts.Count}" + string.Concat(piece.Darts
                        .Select(d => GebeCAD.Core.Construction.DartGeometry.Problem(editor.Document, piece, d))
                        .OfType<string>().Distinct().Select(m => "\n⚠ " + m)) : "")
                    + (piece.Pleats.Count + piece.Gathers.Count > 0 ? $"\nPliegues: {piece.Pleats.Count} · Fruncidos: {piece.Gathers.Count(g => editor.Document.GatherFits(piece, g))}" : "")
                    + string.Concat(piece.Gathers.Where(g => editor.Document.GatherFits(piece, g))
                        .Select(g => editor.Document.GatherWarning(piece, g)).OfType<string>().Select(m => "\n⚠ " + m))
                    + $"\nHilo: {Tools.RotatePieceTool.Normalize(Tools.RotatePieceTool.GrainAngle(piece)):0.#}° respecto a la horizontal"
                    + (piece.Internals.Count > 0 ? $" · Internas: {piece.Internals.Count}" + (piece.Internals.Any(i => i.Fold) ? " (con lomo)" : "") : "")
                    + ProductionInfo(piece)
                    + MeasuresBySize(piece);
            }
            catch (ArgumentException e)
            {
                PieceInfoText.Text = e.Message;
            }
            FillPieceInfoRows(PieceInfoText.Text);
        }

        RefreshDimensionsCard();
        RefreshStoredCard();
        RefreshGroupsCard();
        EmptyHint.Visibility = point is null && line is null && piece is null && MultiGradeBox.Visibility != Visibility.Visible
            && DimensionsBox.Visibility != Visibility.Visible && StoredBox.Visibility != Visibility.Visible && GroupsBox.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Corte del modelo y costuras por talla de la pieza (0.19), si los tiene.</summary>
    private string ProductionInfo(PieceEntity piece)
    {
        var doc = editor.Document;
        var text = GebeCAD.Core.Production.Cutting.Label(doc, piece) is { } cut ? "\n" + cut : "";
        foreach (var e in doc.Model.SeamExceptions.Where(e => e.PieceId == piece.Id))
            text += $"\nMargen tramo {e.EdgeIndex + 1}, {(e.FromSize == e.ToSize ? "talla " + e.FromSize : $"tallas {e.FromSize}–{e.ToSize}")}: {Units.Format(e.SeamMm)} {Units.Symbol}";
        return text;
    }

    /// <summary>Medidas en todas las tallas (0.18 #11), solo si algún punto de la pieza escala.</summary>
    private string MeasuresBySize(PieceEntity piece)
    {
        var doc = editor.Document;
        if (doc.Sizes.StepCount == 0) return "";
        var ids = piece.Edges.SelectMany(e => doc.FindLine(e.LineId)?.PointIds ?? []).Distinct();
        if (!ids.Any(id => doc.FindPoint(id)?.Grade is not null)) return "";
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        return "\n\nPor talla (costura · corte · área):" + string.Concat(GebeCAD.Core.Construction.PieceMeasures.BySize(doc, piece.Id).Select(r =>
            $"\n{r.Size}: {Units.Format(r.SewPerimeterMm)} · {Units.Format(r.CutPerimeterMm)} {Units.Symbol} · {(r.AreaMm2 / 100).ToString("0.0", es)} cm²"));
    }

    private readonly Chrome.GuideStrip guide = new();
    private readonly Chrome.AlertToast toast = new();

    private void UpdateHint()
    {
        if (GuideHost.Content is null) GuideHost.Content = guide;
        // La regla de los bordes (0.49) no se tapa.
        var edge = !markerMode && Surface.ShowRulers ? Drawing.DrawingSurface.RulerPx : 0;
        GuideHost.Margin = new Thickness(10 + edge, 8 + edge, 10, 0);
        if (markerMode)
        {
            guide.ShowMarker(Units.Text(MarkerArea.Hint));
            return;
        }
        var tool = tools[currentTool];
        guide.Show(GebeCAD.Core.Ui.CommandCatalog.Find(currentTool)?.Name ?? "", tool is ILineMeasureTool { PopupLine: not null } ? Chrome.DataBox.StepOf(tool) : Units.Text(tool.Hint), tool.UsesFinish, tool.HasPopup, currentTool != "select");
        dataBox?.Sync();
    }

    private void UpdateZoomText() => ZoomText.Text = $"Zoom: {Surface.View.ZoomPercent:0} %";

    private void OnThemeChanged()
    {
        shownPieceInfo = null;
        Surface.InvalidateVisual();
        MarkerArea.InvalidateVisual();
        UpdatePanels();
    }

    /// <summary>
    /// Ficha técnica de la pieza (rediseño 0.25): cada dato en su renglón con su icono; un separador antes de los
    /// recuentos. Los avisos (⚠) en rojo.
    /// </summary>
    /// <summary>Lo que ya está escrito en la ficha de la pieza: si no cambia, no se vuelve a montar.</summary>
    private string? shownPieceInfo;

    private void FillPieceInfoRows(string text)
    {
        if (text == shownPieceInfo) return;
        shownPieceInfo = text;
        PieceInfoRows.Children.Clear();
        foreach (var line in text.Split('\n'))
        {
            var (icon, separator) = line switch
            {
                _ when line.StartsWith("Perímetro de costura", StringComparison.Ordinal) => ("IconPerimeter", false),
                _ when line.StartsWith("Perímetro de corte", StringComparison.Ordinal) => ("IconPerimeter2", false),
                _ when line.StartsWith("Área", StringComparison.Ordinal) => ("IconRectangle", false),
                _ when line.StartsWith("Simétrica", StringComparison.Ordinal) => ("IconUnfold", false),
                _ when line.StartsWith("Margen", StringComparison.Ordinal) => ("IconSeam", false),
                _ when line.StartsWith("Tramos", StringComparison.Ordinal) => ("IconLine", true),
                _ when line.StartsWith("Taladros", StringComparison.Ordinal) => ("IconDrill", false),
                _ when line.StartsWith("Pinzas", StringComparison.Ordinal) => ("IconDart", false),
                _ when line.StartsWith("Pliegues", StringComparison.Ordinal) => ("IconPleat", false),
                _ when line.StartsWith("Hilo", StringComparison.Ordinal) => ("IconGrain", false),
                _ => ((string?)null, false),
            };
            if (separator) PieceInfoRows.Children.Add(new System.Windows.Shapes.Rectangle { Height = 1, Fill = DialogParts.Res("CardBorderBrush"), Margin = new Thickness(0, 4, 0, 6) });
            var warning = line.StartsWith('⚠');
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            FrameworkElement mark = icon is not null
                ? new System.Windows.Shapes.Path
                {
                    Data = (Geometry)FindResource(icon), Width = 14, Height = 14, Stretch = Stretch.Uniform, StrokeThickness = 1.4,
                    Stroke = DialogParts.Res("MutedTextBrush"), StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 8, 0),
                }
                : new FrameworkElement { Width = 14, Margin = new Thickness(0, 0, 8, 0) };
            DockPanel.SetDock(mark, Dock.Left);
            row.Children.Add(mark);
            // 0.26: el valor de cada dato en negrita; el nombre del dato, normal.
            var block = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = DialogParts.Res(warning ? "ErrorBrush" : "TextBrush") };
            foreach (var run in GebeCAD.Core.Ui.InfoRuns.Parse(line))
                block.Inlines.Add(new System.Windows.Documents.Run(run.Text) { FontWeight = run.Bold ? FontWeights.SemiBold : FontWeights.Normal });
            row.Children.Add(block);
            PieceInfoRows.Children.Add(row);
        }
    }

    /// <summary>Errores mostrados desde que se abrió la ventana (el pop-up lo usa para saber si se rechazaron sus valores).</summary>
    private int messagesShown;

    private void ShowMessage(string message)
    {
        messagesShown++;
        MessageText.Foreground = ErrorBrush;
        MessageText.Text = Units.Text(message);
        toast.Show(Units.Text(message), error: true);
    }

    private void ShowResult(string message)
    {
        resultsShown++;
        MessageText.Foreground = ResultBrush;
        MessageText.Text = message;
        toast.Show(message, error: false);
    }

    private static Brush ErrorBrush => DialogParts.Res("ErrorBrush");
    private static Brush ResultBrush => DialogParts.Res("ResultBrush");

    /// <summary>Aviso de un problema: la primera frase hace de título y el resto de detalle.</summary>
    private void ShowError(string message)
    {
        var cut = message.IndexOf("\n\n", StringComparison.Ordinal);
        AppDialog.Tell(this, DialogKind.Warning, cut < 0 ? message : message[..cut], cut < 0 ? "" : message[(cut + 2)..]);
    }

    private void ToolMenu_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string key }) Execute(key);
    }

    private void SelectTool(string key) => ActivateTool(key);

    /// <summary>F2: si se está escribiendo en el panel derecho, vuelve al lienzo; si no, va al primer campo del panel.</summary>
    internal void ToggleValuesFocus()
    {
        var area = markerMode ? (FrameworkElement)MarkerArea : Surface;
        var panel = markerMode ? (Panel)MarkerPanel : ToolInputsPanel;
        if (panel.IsKeyboardFocusWithin || Keyboard.FocusedElement is TextBox)
        {
            area.Focus();
            Keyboard.Focus(area);
            return;
        }
        if (FirstTextBox(panel) is not { } box)
        {
            ShowMessage("Esta herramienta no tiene valores que escribir (F2 salta a ellos cuando los tiene).");
            return;
        }
        box.Focus();
        Keyboard.Focus(box);
        box.SelectAll();
    }

    private static TextBox? FirstTextBox(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is TextBox { IsVisible: true, IsEnabled: true } t) return t;
            if (FirstTextBox(child) is { } found) return found;
        }
        return null;
    }

    /// <summary>Atajos de una tecla para las herramientas (no actúan mientras se escribe en un campo).</summary>
    private void Window_PreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // F2: del lienzo a los valores y vuelta. F10: Patrón ↔ Marcada (0.20). Funcionan también escribiendo en un campo.
        var plain = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers == ModifierKeys.None && plain is Key.F2 or Key.F10)
        {
            if (plain == Key.F2) ToggleValuesFocus();
            else (markerMode ? PatternModeButton : MarkerModeButton).IsChecked = true;
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.D1 or Key.D2)
        {
            (e.Key == Key.D1 ? PatternModeButton : MarkerModeButton).IsChecked = true;
            e.Handled = true;
            return;
        }
        if (!markerMode && Keyboard.FocusedElement is not TextBox
            && ComboText(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers) is { } combo
            && ComboKeys.TryGetValue(combo, out var comboId))
        {
            Execute(comboId);
            e.Handled = true;
            return;
        }
        if (markerMode)
        {
            // En la marcada, las teclas son de la marcada.
            e.Handled = MarkerKey(e);
            return;
        }
        if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift) || Keyboard.FocusedElement is TextBox) return;
        switch (e.Key)
        {
            case Key.Add or Key.OemPlus:
                Surface.ZoomCentered(1.25);
                e.Handled = true;
                return;
            case Key.Subtract or Key.OemMinus:
                Surface.ZoomCentered(1 / 1.25);
                e.Handled = true;
                return;
            case Key.D0 or Key.NumPad0:
                Surface.FitToDocument();
                e.Handled = true;
                return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (!LetterKeys.TryGetValue(e.Key, out var id)) return;
        Execute(id);
        e.Handled = true;
    }

    /// <summary>Esc que nadie ha usado antes (una lista abierta, un menú…), esté el foco en el lienzo, en un botón o en un campo.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || markerMode || ribbon.OpenMenuName is not null) return;
        StepBack();
        e.Handled = true;
    }

    private void Shortcuts_Click(object? sender, RoutedEventArgs e) => Execute("shortcuts");

    // ── Entrada numérica ────────────────────────────────────────────────

    private bool TryRead(TextBox box, out double mm)
    {
        if (Units.TryParse(box.Text, out mm))
        {
            ClearError(box);
            return true;
        }
        box.BorderBrush = DialogParts.Res("ErrorBrush");
        ShowMessage("Medida no válida: escribe un número en cm, por ejemplo 12,5");
        box.Focus();
        box.SelectAll();
        return false;
    }

    private static void ClearError(TextBox box) => box.ClearValue(Control.BorderBrushProperty);

    private void Run(GebeCAD.Core.Commands.ICommand command)
    {
        if (editor.TryExecute(command) is { } error) ShowMessage(error);
        else
        {
            MessageText.Text = "";
            toast.Hide();
        }
    }

    private void NumberBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        switch ((sender as FrameworkElement)?.Tag as string)
        {
            case "props": ApplyPoint_Click(sender, e); break;
        }
    }

    private void ApplyPoint_Click(object? sender, RoutedEventArgs e)
    {
        if (editor.SelectedPoint is not { } p) return;
        if (!TryRead(PointX, out var x) || !TryRead(PointY, out var y)) return;
        var delta = new Vec2(x, y) - p.Position;
        if (!delta.NearlyEquals(Vec2.Zero)) Run(new MovePointCommand(p.Id, delta));
    }

    private void PieceName_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        RenamePiece_Click(sender, e);
    }

    private void RenamePiece_Click(object? sender, RoutedEventArgs e)
    {
        if (editor.SelectedPiece is not { } piece || PieceName.Text.Trim() == piece.Name) return;
        Run(new RenamePieceCommand(piece.Id, PieceName.Text));
        Surface.Focus();
    }

    // ── Barra lateral, zoom y nombre de punto ───────────────────────────

    private void RailToggle_Click(object? sender, RoutedEventArgs e)
    {
        SetRailCollapsed(!settings.RailCollapsed);
        settings.Save();
    }

    /// <summary>Barra rápida solo con iconos (plegada) o con iconos y nombres.</summary>
    private void SetRailCollapsed(bool collapsed)
    {
        settings.RailCollapsed = collapsed;
        RailBorder.Width = collapsed ? 60 : 132;
        quickBar.Collapsed = collapsed;
        CustomizeRailLabel.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        ExitRailLabel.Visibility = CustomizeRailLabel.Visibility;
    }

    private void ExitRail_Click(object? sender, RoutedEventArgs e) => Close();

    private void ZoomIn_Click(object? sender, RoutedEventArgs e) => ZoomActive(1.25);

    private void ZoomOut_Click(object? sender, RoutedEventArgs e) => ZoomActive(1 / 1.25);

    private void ZoomActive(double factor)
    {
        if (!markerMode)
        {
            Surface.ZoomCentered(factor);
            return;
        }
        MarkerArea.View.ZoomAt(new Vec2(MarkerArea.ActualWidth / 2, MarkerArea.ActualHeight / 2), factor);
        MarkerArea.InvalidateVisual();
    }

    private void PointName_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        RenameSelectedPoint();
        Surface.Focus();
    }

    private void PointName_LostFocus(object? sender, KeyboardFocusChangedEventArgs e) => RenameSelectedPoint();

    private void RenameSelectedPoint()
    {
        if (editor.SelectedPoint is not { } point || PointName.Text.Trim() == point.Name) return;
        Run(new RenamePointCommand(point.Id, PointName.Text));
        if (editor.SelectedPoint is { } p) PointName.Text = p.Name;
    }

    // ── Escalado ────────────────────────────────────────────────────────

    private readonly List<(TextBox Dx, TextBox Dy)> gradeBoxes = [];

    /// <summary>Puntos a los que se aplica la regla escrita en el panel visible (uno o varios).</summary>
    private int[] gradeTargets = [];

    /// <summary>
    /// Editor de la regla de escalado: un ΔX y ΔY por salto de talla. Sirve para el punto seleccionado o
    /// para varios puntos a la vez (los elegidos con el rectángulo o con Ctrl+clic).
    /// </summary>
    private void BuildGradePanel(StackPanel panel, IReadOnlyList<PointEntity> points)
    {
        panel.Children.Clear();
        gradeBoxes.Clear();
        gradeTargets = points.Select(p => p.Id).ToArray();
        var many = points.Count > 1;
        var sizes = editor.Document.Sizes;
        panel.Children.Add(new TextBlock { Text = many ? $"Escalado de {points.Count} puntos" : "Escalado", Style = (Style)FindResource("CardTitle") });
        if (sizes.StepCount == 0)
        {
            panel.Children.Add(new TextBlock { Text = "Solo hay una talla. Añade tallas en «Tallas».", TextWrapping = TextWrapping.Wrap });
            return;
        }

        // La regla que se muestra: la común a todos, o ninguna si son distintas.
        // Los números van contados con la línea de hilo de cada punto (0.54).
        var first = editor.Document.GradeNumbersOf(points[0].Id);
        var gradeLine = editor.Document.GradeLineOf(points[0].Id);
        var same = points.All(p => SameGrade(editor.Document.GradeNumbersOf(p.Id), first) && editor.Document.GradeLineOf(p.Id)?.Id == gradeLine?.Id);
        var shown = same ? first : null;
        var anyGrade = points.Any(p => p.Grade is not null);
        string info;
        if (!many)
            info = first is null
                ? "Este punto no escala. Escribe cuánto se mueve en cada salto de talla (cm) y pulsa «Aplicar regla»."
                : $"Cuánto se mueve el punto en cada salto de talla (cm). La talla base es {sizes.BaseName}.";
        else if (!anyGrade)
            info = "Ninguno de estos puntos escala. Escribe cuánto se mueven en cada salto de talla (cm) y pulsa «Aplicar regla»: se pone en todos.";
        else if (same)
            info = "Todos tienen la misma regla. Lo que cambies se aplica a todos.";
        else
            info = "Tienen reglas distintas. Lo que escribas sustituye la regla de todos.";
        panel.Children.Add(new TextBlock
        {
            Text = Units.Text(info),
            Style = (Style)FindResource("FieldLabel"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        });

        // Con qué línea de hilo escala, si la pieza tiene más de una (0.54).
        var grainLines = editor.Document.PiecesInUse.Where(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId)).Any(id => editor.Document.FindLine(id)?.Uses(points[0].Id) == true))
            .SelectMany(editor.Document.GradeLinesOf).DistinctBy(l => l.Id).ToArray();
        if (grainLines.Length > 0)
        {
            var axis = new ComboBox { ItemsSource = new[] { "En horizontal y en vertical" }.Concat(grainLines.Select((_, i) => $"Con el hilo {i + 1}")).ToArray(), Margin = new Thickness(0, 0, 0, 8),
                SelectedIndex = points.All(p => editor.Document.GradeLineOf(p.Id)?.Id == gradeLine?.Id) ? gradeLine is null ? 0 : Array.FindIndex(grainLines, l => l.Id == gradeLine.Id) + 1 : -1 };
            axis.SelectionChanged += (_, _) =>
            {
                if (axis.SelectedIndex < 0) return;
                Run(GebeCAD.Core.Construction.GradeLines.Use(editor.Document, gradeTargets, axis.SelectedIndex == 0 ? null : grainLines[axis.SelectedIndex - 1].Id));
                RefreshGradePanels(force: true);
            };
            panel.Children.Add(new TextBlock { Text = "Crece", Style = (Style)FindResource("FieldLabel") });
            panel.Children.Add(axis);
        }

        // Regla con número de la biblioteca (0.18 #7): la que llevan, y poner otra por su número.
        var doc = editor.Document;
        var rule = same && first is not null ? doc.RuleOf(points[0]) : null;
        var ruleRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var ruleBox = new TextBox { Width = 60, Text = rule?.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", Margin = new Thickness(6, 0, 6, 0) };
        var putRule = new Button { Content = "Poner regla", Padding = new Thickness(10, 2, 10, 2) };
        void PutRule()
        {
            if (!int.TryParse(ruleBox.Text.Trim(), out var number))
            {
                ShowMessage(doc.GradeRules.Count == 0 ? "No hay reglas guardadas. Créalas en Escalado › Reglas." : "Escribe el número de la regla.");
                return;
            }
            try
            {
                Run(GebeCAD.Core.Commands.GradeRules.Assign(doc, gradeTargets, number));
            }
            catch (ArgumentException ex)
            {
                ShowMessage(ex.Message);
            }
            RefreshGradePanels(force: true);
        }
        putRule.Click += (_, _) => PutRule();
        ruleBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            PutRule();
        };
        ruleRow.Children.Add(new TextBlock { Text = "Regla nº", VerticalAlignment = VerticalAlignment.Center });
        ruleRow.Children.Add(ruleBox);
        ruleRow.Children.Add(putRule);
        if (rule is not null)
            ruleRow.Children.Add(new TextBlock { Text = rule.Name.Length > 0 ? $"  ({rule.Name})" : "", VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(ruleRow);
        // Tallas alteradas (#11): las que se apartan de su regla por un retoque a mano.
        var altered = points.SelectMany(p => doc.AlteredSizes(p.Id)).Distinct().ToArray();
        if (altered.Length > 0)
        {
            var alteredRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            alteredRow.Children.Add(new TextBlock
            {
                Text = $"Tallas alteradas (retocadas a mano): {string.Join(", ", altered)}. Si cambias la regla, el retoque se conserva.",
                TextWrapping = TextWrapping.Wrap, Foreground = DialogParts.Res("TealBrush"), Margin = new Thickness(0, 0, 0, 4),
            });
            var back = new Button { Content = "Volver a la regla", Padding = new Thickness(10, 2, 10, 2) };
            var number = doc.RuleOf(points[0])?.Number;
            back.Click += (_, _) =>
            {
                if (number is int n) Run(GebeCAD.Core.Commands.GradeRules.Assign(doc, gradeTargets, n));
                RefreshGradePanels(force: true);
            };
            alteredRow.Children.Add(back);
            panel.Children.Add(alteredRow);
        }

        // Ver salto a salto o el total de cada talla desde la base (#5 / #11).
        var totalsView = settings.GradeTotals;
        var viewBox = new CheckBox
        {
            Content = new TextBlock { Text = "Ver el total de cada talla desde la base", TextWrapping = TextWrapping.Wrap },
            IsChecked = totalsView, Margin = new Thickness(0, 0, 0, 8),
        };
        viewBox.Click += (_, _) =>
        {
            settings.GradeTotals = viewBox.IsChecked == true;
            settings.Save();
            RefreshGradePanels(force: true);
        };
        panel.Children.Add(viewBox);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        void Cell(UIElement e, int row, int col)
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, col);
            grid.Children.Add(e);
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Cell(new TextBlock { Text = totalsView ? "Talla" : "Salto", Style = (Style)FindResource("FieldLabel") }, 0, 0);
        Cell(new TextBlock { Text = gradeLine is null ? "ΔX" : "A lo largo", Style = (Style)FindResource("FieldLabel"), Margin = new Thickness(6, 0, 0, 3) }, 0, 1);
        Cell(new TextBlock { Text = gradeLine is null ? "ΔY" : "De través", Style = (Style)FindResource("FieldLabel"), Margin = new Thickness(6, 0, 0, 3) }, 0, 2);
        var blank = many && anyGrade && !same;
        gradeTotalsView = totalsView;
        var totals = shown is not null && shown.Count == sizes.StepCount ? Grading.ToTotals(shown, sizes) : new Vec2[sizes.Count];
        // Con totales, una fila por talla salvo la base (que es 0); salto a salto, una por salto.
        var rows = totalsView ? Enumerable.Range(0, sizes.Count).Where(k => k != sizes.BaseIndex).ToArray() : Enumerable.Range(0, sizes.StepCount).ToArray();
        var r = 0;
        foreach (var i in rows)
        {
            r++;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var value = totalsView ? totals[i] : shown?[i] ?? Vec2.Zero;
            var dx = new TextBox { Text = blank ? "" : Units.Format(value.X), Margin = new Thickness(6, 0, 0, 4) };
            var dy = new TextBox { Text = blank ? "" : Units.Format(value.Y), Margin = new Thickness(6, 0, 0, 4) };
            dx.KeyDown += GradeBox_KeyDown;
            dy.KeyDown += GradeBox_KeyDown;
            var label = totalsView ? sizes.Names[i] : $"{sizes.Names[i]} → {sizes.Names[i + 1]}";
            if (totalsView && altered.Contains(sizes.Names[i])) label += " *";
            Cell(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, r, 0);
            Cell(dx, r, 1);
            Cell(dy, r, 2);
            gradeBoxes.Add((dx, dy));
        }
        panel.Children.Add(grid);

        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        var copyFirst = new Button { Content = "Igual en todos", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6), ToolTip = "Copia el primer salto a todos los demás saltos" };
        copyFirst.Click += (_, _) =>
        {
            // El primer salto, repetido en todos (vale igual viendo saltos o totales).
            if (gradeTargets.Length == 0 || ReadGradeSteps() is not { Length: > 0 } st) return;
            Run(GebeCAD.Core.Construction.GradeLines.Set(editor.Document, gradeTargets, Enumerable.Repeat(st[0], st.Length).ToArray()));
            Surface.Focus();
            RefreshGradePanels(force: true);
        };
        var apply = new Button
        {
            Content = "Aplicar regla", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 6),
            ToolTip = many ? $"Pone esta regla en los {points.Count} puntos" : null,
        };
        apply.Click += (_, _) => ApplyGrade();
        var spread = new Button
        {
            Content = "Repartir por igual", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6),
            ToolTip = "Con el total de la talla más pequeña y el de la más grande, cada salto lleva lo mismo a cada lado de la base",
        };
        spread.Click += (_, _) =>
        {
            if (ReadGradeSteps() is not { } current) return;
            var all = Grading.ToTotals(current, sizes);
            Run(GebeCAD.Core.Construction.GradeLines.Set(editor.Document, gradeTargets, Grading.Distribute(all[0], all[^1], sizes)));
            RefreshGradePanels(force: true);
        };
        buttons.Children.Add(spread);
        buttons.Children.Add(copyFirst);
        buttons.Children.Add(apply);
        if (anyGrade)
        {
            var remove = new Button { Content = many ? "Quitar regla a todos" : "Quitar regla", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 6) };
            remove.Click += (_, _) => Run(GebeCAD.Core.Construction.GradeLines.Set(editor.Document, gradeTargets, null));
            buttons.Children.Add(remove);
        }
        panel.Children.Add(buttons);
    }

    private static bool SameGrade(IReadOnlyList<Vec2>? a, IReadOnlyList<Vec2>? b) =>
        a is null ? b is null : b is not null && a.SequenceEqual(b);

    private void GradeBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        ApplyGrade();
    }

    /// <summary>¿El panel enseña el total de cada talla (true) o salto a salto (false)?</summary>
    private bool gradeTotalsView;

    /// <summary>Saltos escritos en el panel (pasando de totales a saltos si se ven totales), o null si hay un error.</summary>
    private Vec2[]? ReadGradeSteps()
    {
        var values = new List<Vec2>();
        foreach (var (dx, dy) in gradeBoxes)
        {
            if (!TryRead(dx, out var x) || !TryRead(dy, out var y)) return null;
            values.Add(new Vec2(x, y));
        }
        var sizes = editor.Document.Sizes;
        if (!gradeTotalsView) return [.. values];
        var totals = new Vec2[sizes.Count];
        var k = 0;
        for (var i = 0; i < sizes.Count; i++) totals[i] = i == sizes.BaseIndex ? Vec2.Zero : values[k++];
        return Grading.FromTotals(totals, sizes);
    }

    private void ApplyGrade()
    {
        if (gradeTargets.Length == 0) return;
        if (ReadGradeSteps() is not { } steps) return;
        Run(GebeCAD.Core.Construction.GradeLines.Set(editor.Document, gradeTargets, steps));
        Surface.Focus();
        RefreshGradePanels(force: true);
    }

    /// <summary>Muestra el escalado del punto seleccionado o, con varios puntos elegidos, el de todos ellos.</summary>
    private void RefreshGradePanels(bool force = false)
    {
        var doc = editor.Document;
        var many = editor.SelectedPoint is null
            ? editor.SelectedPoints.Select(doc.FindPoint).OfType<PointEntity>().OrderBy(p => p.Id).ToArray()
            : [];
        MultiGradeBox.Visibility = many.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (editor.SelectedPoint is { } point)
        {
            if (force || !GradePanel.IsKeyboardFocusWithin) BuildGradePanel(GradePanel, [point]);
        }
        else if (many.Length > 0)
        {
            if (force || !MultiGradePanel.IsKeyboardFocusWithin) BuildGradePanel(MultiGradePanel, many);
        }
        else
        {
            gradeTargets = [];
        }
    }

    private void GradingToggle_Changed(object? sender, RoutedEventArgs e)
    {
        Surface.ShowGrading = GradingToggle.IsChecked == true;
        Surface.InvalidateVisual();
        CommandStateChanged?.Invoke();
    }

    /// <summary>Largos y tallas a medida (0.45). Desde ella se pasa a elegir en el patrón los puntos de un arreglo.</summary>
    private SpecialSizesWindow NewSpecialSizesWindow() => new(editor.Document, c => editor.TryExecute(c), alteration =>
    {
        PatternModeButton.IsChecked = true;
        ((AlterationTool)tools["alterPoints"]).Choose(alteration);
        Execute("alterPoints");
    }) { Owner = this };

    /// <summary>Tabla de «Medir por tallas»: queda abierta mientras se sigue trabajando.</summary>
    private void ShowLineSizes(IReadOnlyList<GebeCAD.Core.Construction.PieceMeasures.LineRow> rows) =>
        new LineSizesWindow(rows, editor.Document.Sizes.BaseName) { Owner = this }.Show();

    private void Sizes_Click(object? sender, RoutedEventArgs e)
    {
        var dialog = new SizeTableWindow(editor.Document.Sizes) { Owner = this };
        if (dialog.ShowDialog() == true) Run(new SetSizeTableCommand(dialog.Names, dialog.BaseIndex, dialog.KeepShapes));
        RefreshGradePanels(force: true);
    }

    // ── Archivo ─────────────────────────────────────────────────────────

    /// <summary>Si hay cambios sin guardar, pregunta. Devuelve false si el usuario cancela.</summary>
    internal bool ConfirmDiscardChanges()
    {
        if (!editor.Undo.IsDirty) return true;
        var dialog = SaveChangesDialog();
        dialog.ShowDialog();
        return dialog.Choice switch
        {
            0 => Save(),
            1 => true,
            _ => false,
        };
    }

    /// <summary>Aviso de cambios sin guardar: Guardar (Intro), No guardar, Cancelar (Esc).</summary>
    internal AppDialog SaveChangesDialog() =>
        new(this, DialogKind.Question, "¿Guardar los cambios?", $"«{DocumentName}» tiene cambios sin guardar.",
            ["Guardar", "No guardar", "Cancelar"], 0, 2);

    private void New_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges()) return;
        filePath = null;
        editor.Reset(new PatternDocument(settings.DefaultSizeTable, settings.DefaultNotchTypes, settings.DefaultSeamTable));
        ClearRecovery();
        Surface.ResetView();
    }

    private void Open_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges()) return;
        var dialog = new OpenFileDialog { Filter = FileFilter, CheckFileExists = true, InitialDirectory = filePath is null ? PatternFolder : "" };
        if (dialog.ShowDialog(this) == true) OpenFile(dialog.FileName);
    }

    private void OpenFile(string path)
    {
        PatternDocument doc;
        try
        {
            doc = GbcSerializer.Load(path);
        }
        catch (GbcFormatException ex)
        {
            ShowError($"No se puede abrir «{Path.GetFileName(path)}».\n\n{ex.Message}");
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ShowError($"No se puede abrir «{Path.GetFileName(path)}».\n\n{ex.Message}");
            return;
        }
        filePath = path;
        editor.Reset(doc);
        Surface.FitToDocument();
        AddRecent(path);
    }

    private void Save_Executed(object? sender, ExecutedRoutedEventArgs e) => Save();

    private void SaveAs_Executed(object? sender, ExecutedRoutedEventArgs e) => SaveAs();

    private bool Save() => filePath is null ? SaveAs() : SaveTo(filePath);

    private bool SaveAs()
    {
        var dialog = new SaveFileDialog
        {
            Filter = FileFilter,
            DefaultExt = ".gbc",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = filePath is null ? PatternFolder : "",
            FileName = filePath is null ? "Sin título.gbc" : Path.GetFileName(filePath),
        };
        return dialog.ShowDialog(this) == true && SaveTo(dialog.FileName);
    }

    private bool SaveTo(string path)
    {
        try
        {
            GbcSerializer.Save(editor.Document, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ShowError($"No se ha podido guardar. Si el archivo ya existía, no se ha modificado.\n\n{ex.Message}");
            return false;
        }
        filePath = path;
        editor.Undo.MarkSaved();
        ClearRecovery();
        AddRecent(path);
        return true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && !skipClosePrompt && !ConfirmDiscardChanges()) e.Cancel = true;
        if (!e.Cancel)
        {
            autosaveTimer.Stop();
            ClearRecovery();
        }
    }

    private void Exit_Click(object? sender, RoutedEventArgs e) => Close();

    // ── Editar ──────────────────────────────────────────────────────────

    private void Undo_CanExecute(object? sender, CanExecuteRoutedEventArgs e) => e.CanExecute = editor.Undo.CanUndo;

    private void Redo_CanExecute(object? sender, CanExecuteRoutedEventArgs e) => e.CanExecute = editor.Undo.CanRedo;

    private void Delete_CanExecute(object? sender, CanExecuteRoutedEventArgs e) => e.CanExecute = CanDelete;

    /// <summary>¿Hay algo elegido que se pueda borrar?</summary>
    internal bool CanDelete => markerMode
        ? MarkerArea.SelectedIndex is not null || MarkerArea.SelectedFlaw is not null || MarkerArea.SelectedGuide is not null
        : editor.HasMultiSelection || editor.SelectedDimensions.Count > 0 || editor.SelectedPointId is not null || editor.SelectedLineId is not null || editor.SelectedPieceId is not null;

    private void Undo_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        tools[currentTool].Cancel();
        MarkerArea.CancelHold();
        editor.Undo.Undo();
    }

    private void Redo_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        tools[currentTool].Cancel();
        MarkerArea.CancelHold();
        editor.Undo.Redo();
    }

    private void Delete_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        if (markerMode)
        {
            MarkerArea.ReturnSelectedToTray();
            return;
        }
        tools[currentTool].Cancel();
        // Cotas elegidas (con Seleccionar): se quitan; si también hay puntos o líneas, van detrás.
        if (editor.SelectedDimensions.Count > 0)
        {
            Run(new RemoveDimensionsCommand(editor.SelectedDimensions.Where(i => i < editor.Document.Dimensions.Count).ToArray()));
            if (!editor.HasMultiSelection)
            {
                editor.ClearSelection();
                return;
            }
        }
        if (editor.HasMultiSelection)
        {
            var (lines, points) = (editor.SelectedLines.ToArray(), editor.SelectedPoints.ToArray());
            Run(Deletion.Of(editor.Document, lines, points));
            editor.ClearSelection();
        }
        else if (editor.SelectedPointId is int p) Run(new DeletePointCommand(p));
        else if (editor.SelectedLineId is int l) Run(new DeleteLineCommand(l));
        else if (editor.SelectedPieceId is int pc) Run(new DeletePieceCommand(pc));
    }

    // ── Ver y Ayuda ─────────────────────────────────────────────────────

    private void Fit_Click(object? sender, RoutedEventArgs e)
    {
        if (markerMode) MarkerArea.FitToFabric();
        else Surface.FitToDocument();
    }

    private bool updating;

    private async void Update_Click(object? sender, RoutedEventArgs e)
    {
        if (updating) return;
        updating = true;
        try
        {
            await Update.UpdateService.CheckAndInstallAsync(this);
        }
        finally
        {
            updating = false;
        }
    }

    /// <summary>Prueba de humo: dibuja un patrón con todo tipo de elementos y activa cada herramienta.</summary>
    internal void RunSmokeTest()
    {
        // La hora de cada pieza (0.54), fija: así se puede comparar lo que sale de una forma y de otra.
        StampPieces.Now = () => new DateTime(2026, 1, 2, 10, 30, 0);
        void Must(GebeCAD.Core.Commands.ICommand c)
        {
            if (editor.TryExecute(c) is { } error) throw new InvalidOperationException(error);
        }

        var rect = GebeCAD.Core.Construction.Construct.Rectangle(Vec2.Zero, 200, 300);
        Must(rect);
        Must(GebeCAD.Core.Construction.Construct.Curve([(null, new Vec2(300, 0)), (null, new Vec2(350, 80)), (null, new Vec2(420, 20))]));
        var contour = GebeCAD.Core.Construction.Contours.FindAt(editor.Document, new Vec2(100, 150))
            ?? throw new InvalidOperationException("No se encontró el contorno del rectángulo.");
        var piece = new CreatePieceCommand(contour);
        Must(piece);
        Must(new SetSeamCommand(piece.CreatedId, 0, 20));
        Must(new AddNotchCommand(piece.CreatedId, rect.CreatedLineIds[0], 50));
        editor.SelectPiece(piece.CreatedId);
        Surface.FitToDocument();

        foreach (var key in GebeCAD.Core.Ui.CommandCatalog.All.Where(c => c.Kind == GebeCAD.Core.Ui.UiCommandKind.Tool).Select(c => c.Id))
        {
            Execute(key);
            if (currentTool != key || !IsChecked(key)) throw new InvalidOperationException($"No se pudo activar la herramienta «{key}».");
            Surface.Tool!.OnMouseMove(new Vec2(100, 100), Surface.View.ScreenToWorld(new Vec2(100, 100)));
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        }
        Must(new SetGradeCommand(rect.CreatedPointIds[2], [new Vec2(10, 10), new Vec2(10, 10), new Vec2(10, 10), new Vec2(10, 10)]));
        Must(new CopyGradeCommand(rect.CreatedPointIds[2], rect.CreatedPointIds[1], true, false));
        GradingToggle.IsChecked = true;
        editor.SelectLine(rect.CreatedLineIds[1]);
        editor.SelectPoint(rect.CreatedPointIds[2]);
        if (gradeBoxes.Count != 4) throw new InvalidOperationException("El editor de escalado no muestra los 4 saltos.");
        Must(new SetSizeTableCommand(["34", "36", "38", "40", "42", "44"], 3));
        Must(new RenamePointCommand(rect.CreatedPointIds[0], "Cintura"));

        // Ajustes: la ventana se construye bien y cambiar a mm y volver a cm no rompe nada.
        _ = new SettingsWindow(settings);
        var mm = settings.Clone();
        mm.Unit = "mm";
        mm.ShowGrid = false;
        ApplySettings(mm, LengthUnit.Cm);
        if (!PointX.Text.Contains(',') || Units.Symbol != "mm") throw new InvalidOperationException("El cambio a milímetros no se aplicó.");
        ApplySettings(settings, LengthUnit.Mm);
        if (Units.Symbol != "cm") throw new InvalidOperationException("No se volvió a centímetros.");
        SetRailCollapsed(true);
        UpdateLayout();
        SetRailCollapsed(false);
        Surface.ZoomCentered(1.25);
        Surface.ZoomCentered(0.8);
        editor.SelectPoint(rect.CreatedPointIds[1]);
        if (gradeBoxes.Count != 5) throw new InvalidOperationException("El editor de escalado no se adapta a la nueva tabla de tallas.");
        Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
    }

    /// <summary>Estado típico de trabajo para la segunda captura: sin nido de tallas, herramienta Seleccionar, pieza seleccionada.</summary>
    internal void PrepareCleanScreenshot()
    {
        GradingToggle.IsChecked = false;
        SelectTool("select");
        if (editor.Document.Pieces.FirstOrDefault() is { } piece) editor.SelectPiece(piece.Id);
        Surface.FitToDocument();
    }

    /// <summary>Guarda una imagen PNG de la ventana (para revisar el diseño en la integración continua).</summary>
    internal void SaveScreenshot(string path) => SaveWindowImage(this, path);

    /// <summary>Abre la ventana de Ajustes y guarda la imagen de cada apartado (solo para la prueba de humo).</summary>
    internal void SaveSettingsScreenshot(string path)
    {
        var folder = System.IO.Path.GetDirectoryName(path)!;
        var window = new SettingsWindow(settings) { Owner = this };
        window.Show();
        try
        {
            var tooTall = new List<SettingsPage>();
            void Shot(SettingsPage page, string name)
            {
                window.Go(page);
                SaveWindowImage(window, System.IO.Path.Combine(folder, name + ".png"));
                if (!window.Fits) tooTall.Add(page);
            }
            Shot(SettingsPage.Look, "ajustes");
            Shot(SettingsPage.Drawing, "ajustes-dibujo");
            Shot(SettingsPage.NewProjects, "ajustes-proyectos");
            Shot(SettingsPage.Copies, "ajustes-copias");
            Shot(SettingsPage.Menus, "ajustes-menus");
            Shot(SettingsPage.Updates, "ajustes-actualizaciones");
            Shot(SettingsPage.About, "ajustes-acerca");
            window.ShowFound(new Core.Update.AppVersion(9, 0, 0), "Hay una versión nueva: la 9.0.0.");
            Shot(SettingsPage.Updates, "ajustes-version-nueva");
            if (tooTall.Count > 0) throw new InvalidOperationException($"Ajustes: no cabe sin barra de desplazamiento: {string.Join(", ", tooTall)}.");
            if (!window.RefusesWrongSeam()) throw new InvalidOperationException("Ajustes: un margen mal escrito no debe guardarse, y se enseña dónde está.");
            SaveWindowImage(window, System.IO.Path.Combine(folder, "ajustes-error.png"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Muestra una ventana secundaria, guarda su imagen y la cierra (solo para la prueba de humo).</summary>
    internal static void SaveDialogScreenshot(Window dialog, string? path)
    {
        dialog.Show();
        try
        {
            if (path is not null) SaveWindowImage(dialog, path);
        }
        finally
        {
            dialog.Close();
        }
    }

    private static void SaveWindowImage(Window window, string path)
    {
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        SaveElementImage((FrameworkElement)window.Content, path);
    }

    /// <summary>A cuántos píxeles sale cada punto de las capturas: 1 en las pruebas y 2 en las del README, para que se lean bien.</summary>
    internal static double ShotScale { get; set; } = 1;

    /// <summary>Guarda la imagen de un elemento (una parte de la ventana o el contenido de un panel emergente).</summary>
    internal static void SaveElementImage(FrameworkElement content, string path)
    {
        content.UpdateLayout();
        content.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        var width = (int)Math.Ceiling(content.ActualWidth);
        var height = (int)Math.Ceiling(content.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(DialogParts.Res("InspectorBackBrush"), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(content) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, width, height), Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
                null, new Rect(0, 0, width, height));
        }
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(width * ShotScale), (int)(height * ShotScale), 96 * ShotScale, 96 * ShotScale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    /// <summary>Cierra sin volver a preguntar por cambios (el usuario ya respondió antes de actualizar).</summary>
    internal void CloseWithoutPrompt()
    {
        skipClosePrompt = true;
        Close();
    }
}

using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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

    public MainWindow(string? fileToOpen = null)
    {
        InitializeComponent();

        tools = new()
        {
            ["select"] = new SelectTool(editor, () => Surface.View),
            ["point"] = new PointTool(editor, ShowMessage),
            ["line"] = new LineTool(editor, () => Surface.View, ShowMessage),
            ["move"] = new MoveTool(editor, () => Surface.View),
        };

        Surface.Editor = editor;
        Surface.CursorMoved += w => CursorText.Text = $"X {InputParser.FormatCm(w.X)}  Y {InputParser.FormatCm(w.Y)} cm";
        Surface.ViewChanged += UpdateZoomText;
        Surface.ToolStateChanged += UpdateHint;
        editor.Changed += OnEditorChanged;

        SelectToolButton.IsChecked = true;
        OnEditorChanged();

        if (fileToOpen is not null)
            Loaded += (_, _) => OpenFile(fileToOpen);
    }

    // ── Estado y paneles ────────────────────────────────────────────────

    private string DocumentName => filePath is null ? "Sin título" : Path.GetFileName(filePath);

    private void OnEditorChanged()
    {
        Title = $"GEBECAD Professional — {DocumentName}{(editor.Undo.IsDirty ? " *" : "")}";
        UpdatePanels();
        UpdateHint();
        Surface.InvalidateVisual();
        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdatePanels()
    {
        NewPointBox.Visibility = currentTool == "point" ? Visibility.Visible : Visibility.Collapsed;
        MoveBox.Visibility = currentTool == "move" ? Visibility.Visible : Visibility.Collapsed;
        MoveBox.IsEnabled = editor.SelectedPointId is not null;

        var point = editor.SelectedPoint;
        PointPropsBox.Visibility = point is null ? Visibility.Collapsed : Visibility.Visible;
        if (point is not null)
        {
            PointNameText.Text = point.Name;
            PointX.Text = InputParser.FormatCm(point.Position.X);
            PointY.Text = InputParser.FormatCm(point.Position.Y);
            ClearError(PointX);
            ClearError(PointY);
        }

        var line = editor.SelectedLine;
        LinePropsBox.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
        if (line is not null)
        {
            var a = editor.Document.FindPoint(line.StartPointId)!;
            var b = editor.Document.FindPoint(line.EndPointId)!;
            LineInfoText.Text = $"{a.Name} → {b.Name}\nLongitud: {InputParser.FormatCm(editor.Document.LineLength(line))} cm";
        }

        EmptyHint.Visibility = point is null && line is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateHint() => HintText.Text = tools[currentTool].Hint;

    private void UpdateZoomText() => ZoomText.Text = $"Zoom {Surface.View.ZoomPercent:0} %";

    private void ShowMessage(string message) => MessageText.Text = message;

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "GEBECAD", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void Tool_Checked(object? sender, RoutedEventArgs e)
    {
        if (tools is null || sender is not RadioButton { Tag: string key }) return;
        tools[currentTool].Cancel();
        currentTool = key;
        Surface.Tool = tools[key];
        MessageText.Text = "";
        UpdatePanels();
        UpdateHint();
        Surface.InvalidateVisual();
    }

    // ── Entrada numérica ────────────────────────────────────────────────

    private bool TryRead(TextBox box, out double mm)
    {
        if (InputParser.TryParseCm(box.Text, out mm))
        {
            ClearError(box);
            return true;
        }
        box.BorderBrush = Brushes.Red;
        ShowMessage("Medida no válida: escribe un número en cm, por ejemplo 12,5");
        box.Focus();
        box.SelectAll();
        return false;
    }

    private static void ClearError(TextBox box) => box.ClearValue(Control.BorderBrushProperty);

    private void Run(GebeCAD.Core.Commands.ICommand command)
    {
        if (editor.TryExecute(command) is { } error) ShowMessage(error);
        else MessageText.Text = "";
    }

    private void NumberBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        switch ((sender as FrameworkElement)?.Tag as string)
        {
            case "new": CreatePoint_Click(sender, e); break;
            case "move": Move_Click(sender, e); break;
            case "props": ApplyPoint_Click(sender, e); break;
        }
    }

    private void CreatePoint_Click(object? sender, RoutedEventArgs e)
    {
        if (!TryRead(NewPointX, out var x) || !TryRead(NewPointY, out var y)) return;
        var command = new AddPointCommand(new Vec2(x, y));
        Run(command);
        if (command.CreatedId != 0 && editor.Document.FindPoint(command.CreatedId) is not null)
            editor.SelectPoint(command.CreatedId);
    }

    private void Move_Click(object? sender, RoutedEventArgs e)
    {
        if (editor.SelectedPointId is not int id)
        {
            ShowMessage("Primero haz clic en el punto que quieres mover.");
            return;
        }
        if (!TryRead(MoveDx, out var dx) || !TryRead(MoveDy, out var dy)) return;
        Run(new MovePointCommand(id, new Vec2(dx, dy)));
    }

    private void ApplyPoint_Click(object? sender, RoutedEventArgs e)
    {
        if (editor.SelectedPoint is not { } p) return;
        if (!TryRead(PointX, out var x) || !TryRead(PointY, out var y)) return;
        var delta = new Vec2(x, y) - p.Position;
        if (!delta.NearlyEquals(Vec2.Zero)) Run(new MovePointCommand(p.Id, delta));
    }

    // ── Archivo ─────────────────────────────────────────────────────────

    /// <summary>Si hay cambios sin guardar, pregunta. Devuelve false si el usuario cancela.</summary>
    internal bool ConfirmDiscardChanges()
    {
        if (!editor.Undo.IsDirty) return true;
        var answer = MessageBox.Show(this, $"¿Quieres guardar los cambios en «{DocumentName}»?", "GEBECAD",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer switch
        {
            MessageBoxResult.Yes => Save(),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    private void New_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges()) return;
        filePath = null;
        editor.Reset(new PatternDocument());
        Surface.ResetView();
    }

    private void Open_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        if (!ConfirmDiscardChanges()) return;
        var dialog = new OpenFileDialog { Filter = FileFilter, CheckFileExists = true };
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
        return true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && !skipClosePrompt && !ConfirmDiscardChanges()) e.Cancel = true;
    }

    private void Exit_Click(object? sender, RoutedEventArgs e) => Close();

    // ── Editar ──────────────────────────────────────────────────────────

    private void Undo_CanExecute(object? sender, CanExecuteRoutedEventArgs e) => e.CanExecute = editor.Undo.CanUndo;

    private void Redo_CanExecute(object? sender, CanExecuteRoutedEventArgs e) => e.CanExecute = editor.Undo.CanRedo;

    private void Delete_CanExecute(object? sender, CanExecuteRoutedEventArgs e) =>
        e.CanExecute = editor.SelectedPointId is not null || editor.SelectedLineId is not null;

    private void Undo_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        tools[currentTool].Cancel();
        editor.Undo.Undo();
    }

    private void Redo_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        tools[currentTool].Cancel();
        editor.Undo.Redo();
    }

    private void Delete_Executed(object? sender, ExecutedRoutedEventArgs e)
    {
        tools[currentTool].Cancel();
        if (editor.SelectedPointId is int p) Run(new DeletePointCommand(p));
        else if (editor.SelectedLineId is int l) Run(new DeleteLineCommand(l));
    }

    // ── Ver y Ayuda ─────────────────────────────────────────────────────

    private void Fit_Click(object? sender, RoutedEventArgs e) => Surface.FitToDocument();

    private void About_Click(object? sender, RoutedEventArgs e) =>
        MessageBox.Show(this,
            $"GEBECAD Professional {App.CurrentVersion}\n\n" +
            "CAD de patronaje textil para Windows, gratuito y sin conexión.\n" +
            "No recopila datos. Solo se conecta a Internet cuando pulsas «Buscar actualizaciones».\n\n" +
            "Licencia pendiente de definir. Todos los derechos reservados.",
            "Acerca de GEBECAD", MessageBoxButton.OK, MessageBoxImage.Information);

    private async void Update_Click(object? sender, RoutedEventArgs e)
    {
        UpdateMenuItem.IsEnabled = false;
        try
        {
            await Update.UpdateService.CheckAndInstallAsync(this);
        }
        finally
        {
            UpdateMenuItem.IsEnabled = true;
        }
    }

    /// <summary>Cierra sin volver a preguntar por cambios (el usuario ya respondió antes de actualizar).</summary>
    internal void CloseWithoutPrompt()
    {
        skipClosePrompt = true;
        Close();
    }
}

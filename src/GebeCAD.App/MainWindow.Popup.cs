using System.Windows;
using System.Windows.Controls;
using GebeCAD.App.Chrome;
using GebeCAD.App.Tools;
using GebeCAD.Core.Geometry;

namespace GebeCAD.App;

/// <summary>La caja de datos común (0.28): en el panel derecho y junto al cursor (doble botón o Tab).</summary>
public partial class MainWindow
{
    private int popupRequests;
    private ValuePopup? valuePopup;
    private DataBox? dataBox;

    /// <summary>Modo Valor: línea elegida con un clic, a la espera de que se escriban las medidas (sitio del clic, mm).</summary>
    private Vec2? pinned;

    private ValuePopup Values => valuePopup ??= new ValuePopup(Surface, OnPopupChanged, ShowMessage, () => messagesShown, SetValueMode);

    private void OnPopupRequested(Vec2 screenPx, Vec2 worldMm)
    {
        popupRequests++;
        if (markerMode) return;
        MessageText.Text = "";
        Unpin();
        var tool = tools[currentTool];
        var anchor = tool.Anchor is { } a ? Surface.View.WorldToScreen(a) : (Vec2?)null;
        if (Values.Show(tool, screenPx, worldMm, editor.Snap(screenPx, worldMm, Surface.View), anchor) is { } why) ShowMessage(why);
    }

    private void OnPopupChanged()
    {
        BuildToolInputs(tools[currentTool].Inputs);
        UpdatePanels();
        UpdateHint();
        Surface.InvalidateVisual();
    }

    /// <summary>Muestra en el panel derecho la caja de datos de la herramienta activa.</summary>
    private void BuildToolInputs(ToolInputs? inputs)
    {
        ToolInputsPanel.Children.Clear();
        dataBox = null;
        if (BuildInfoPanel()) return;
        ToolInputsBox.Visibility = inputs is null ? Visibility.Collapsed : Visibility.Visible;
        if (inputs is null) return;
        ToolInputsTitle.Text = inputs.Title;
        dataBox = new DataBox(tools[currentTool], inputs, new DataBoxHost("panel", OnDataChanged, CommitValues, StepBack, SetValueMode, EnterKeepsOpen: true));
        ToolInputsPanel.Children.Add(dataBox);
    }

    private void OnDataChanged()
    {
        UpdateHint();
        Surface.InvalidateVisual();
    }

    /// <summary>
    /// Cursor (false) o Valor (true), para todas las herramientas y hasta que se cambie. Al pasar a Cursor se vacían
    /// las medidas que puede dar el ratón, para que vuelvan a mandar los clics.
    /// </summary>
    internal void SetValueMode(bool value)
    {
        ToolInputs.ValueMode = value;
        if (!value)
        {
            Unpin();
            foreach (var tool in tools.Values)
            {
                tool.Inputs?.ClearTyped();
                if (tool is ILineMeasureTool { PopupLine: null } line) line.FromStartOverride = null;
            }
        }
        OnDataChanged();
    }

    /// <summary>Botones Aplicar (seguir) y Aceptar (terminar) del panel.</summary>
    private bool CommitValues(bool keepGoing) => CommitValues(keepGoing, fromMenu: false);

    private bool CommitValues(bool keepGoing, bool fromMenu)
    {
        MessageText.Text = "";
        var tool = tools[currentTool];
        if (dataBox?.Validate() == false)
        {
            ShowMessage("Hay un valor que no es un número ni una operación válida (por ejemplo 12,5 o 40/4).");
            return false;
        }
        var errors = messagesShown;
        if (pinned is { } at && tool is ILineMeasureTool { PopupLine: { } line } measure)
        {
            measure.ApplyAt(Surface.View.WorldToScreen(at), at);
            // La línea pudo partirse o desaparecer: solo se sigue si aún está bajo ese sitio.
            if (messagesShown == errors && (!keepGoing || measure.LineAt(Surface.View.WorldToScreen(at))?.Id != line.Id)) Unpin();
        }
        else if (!keepGoing && tool.UsesFinish && tool.Inputs?.HasTyped != true) AcceptOrLeave(tool.Finish, fromMenu);
        else if (tool.Inputs?.ButtonText is not null || (tool is StepTool steps && steps.CanSubmit(keepGoing)))
        {
            if (keepGoing) tool.Submit();
            else AcceptOrLeave(tool.Submit, fromMenu);
        }
        else if (!keepGoing) LeaveTool();
        else ShowMessage(DataBox.StepOf(tool));
        var ok = messagesShown == errors;
        if (ok && !keepGoing) Surface.Focus();
        OnDataChanged();
        return ok;
    }

    private void CancelValues()
    {
        MessageText.Text = "";
        tools[currentTool].Cancel();
        tools[currentTool].Inputs?.ClearTyped();
        ResetPointMode();
        Unpin();
        Surface.Focus();
        OnDataChanged();
    }

    private void Unpin()
    {
        if (pinned is null) return;
        pinned = null;
        foreach (var tool in tools.Values.OfType<ILineMeasureTool>()) tool.PopupLine = null;
        BuildToolInputs(tools[currentTool].Inputs);
    }

    /// <summary>
    /// Modo Valor sin nada escrito: el clic en una línea no hace nada todavía; la deja elegida y lleva a Ini (o Fin, el
    /// extremo más cercano) para escribir la medida.
    /// </summary>
    private bool TryPin(Vec2 screenPx, Vec2 worldMm)
    {
        if (!ToolInputs.ValueMode || tools[currentTool] is not ILineMeasureTool { OptionIsPercent: true } tool) return false;
        if (tool.Inputs is not { } inputs || !inputs.IsEmpty(0)
            || Enumerable.Range(1, inputs.Values.Length - 1).Any(i => inputs.ItemsOf(i) is null && inputs.FieldOf(i) is null && !inputs.IsEmpty(i))
            || tool.LineAt(screenPx) is not { } line) return false;
        pinned = Polyline.Closest(editor.Document.LinePolyline(line), worldMm).Point;
        tool.PopupLine = line;
        tool.FromStartOverride = tool.NearestIsStart(line, worldMm);
        BuildToolInputs(tool.Inputs);
        dataBox?.FocusFirst();
        return true;
    }
}

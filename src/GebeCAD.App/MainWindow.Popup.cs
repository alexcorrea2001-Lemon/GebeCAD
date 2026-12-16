using GebeCAD.App.Chrome;
using GebeCAD.Core.Geometry;

namespace GebeCAD.App;

/// <summary>Valores exactos junto al cursor (doble botón o Tab).</summary>
public partial class MainWindow
{
    private int popupRequests;
    private ValuePopup? valuePopup;

    private ValuePopup Values => valuePopup ??= new ValuePopup(Surface, OnPopupChanged, ShowMessage, () => messagesShown);

    private void OnPopupRequested(Vec2 screenPx, Vec2 worldMm)
    {
        popupRequests++;
        if (markerMode) return;
        MessageText.Text = "";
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
}

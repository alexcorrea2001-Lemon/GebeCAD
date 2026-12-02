using GebeCAD.Core.Geometry;

namespace GebeCAD.App;

/// <summary>Valores exactos junto al cursor (doble botón o Tab).</summary>
public partial class MainWindow
{
    private int popupRequests;

    private void OnPopupRequested(Vec2 screenPx, Vec2 worldMm) => popupRequests++;
}

using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

internal interface ITool
{
    string Hint { get; }
    void OnMouseDown(Vec2 screenPx, Vec2 worldMm);
    void OnMouseMove(Vec2 screenPx, Vec2 worldMm) { }
    void Cancel() { }
    void Render(DrawingContext dc, ViewTransform view) { }
}

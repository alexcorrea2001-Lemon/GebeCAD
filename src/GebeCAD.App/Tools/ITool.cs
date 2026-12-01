using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

internal interface ITool
{
    string Hint { get; }
    void OnMouseDown(Vec2 screenPx, Vec2 worldMm);
    void OnMouseMove(Vec2 screenPx, Vec2 worldMm) { }
    void OnMouseUp(Vec2 screenPx, Vec2 worldMm) { }

    /// <summary>Intro, doble clic o clic derecho: terminar lo que se está construyendo.</summary>
    void Finish() { }

    /// <summary>Botón del panel o Intro en un campo numérico.</summary>
    void Submit() { }

    void Cancel() { }
    void Render(DrawingContext dc, ViewTransform view) { }

    /// <summary>Campos numéricos de la herramienta, o null si no tiene.</summary>
    ToolInputs? Inputs => null;
}

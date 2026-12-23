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

    /// <summary>Lo que mide el ratón ahora mismo para ese campo de la caja de datos (mm o grados), o null si nada.</summary>
    double? Live(GebeCAD.Core.Input.DataField field) => null;

    /// <summary>Intro, doble clic o «Aceptar» del botón derecho: terminar lo que se está construyendo.</summary>
    void Finish() { }

    /// <summary>Botón del panel o Intro en un campo numérico.</summary>
    void Submit() { }

    void Cancel() { }

    /// <summary>Valores exactos aceptados: el clic que se haría en esa posición, con los valores escritos.</summary>
    void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        OnMouseDown(screenPx, worldMm);
        OnMouseUp(screenPx, worldMm);
    }
    void Render(DrawingContext dc, ViewTransform view) { }

    /// <summary>Campos numéricos de la herramienta, o null si no tiene.</summary>
    ToolInputs? Inputs => null;

    /// <summary>
    /// Actúa al pulsar el botón izquierdo (seleccionar y arrastrar). Las demás reciben el clic al soltar,
    /// para que el doble botón (valores exactos) no deje hecho el primer clic.
    /// </summary>
    bool ActsOnPress => false;

    /// <summary>
    /// Herramienta de dos pasos: pulsar en A y soltar en B cuenta como clic en A y clic en B.
    /// Solo en el primer paso: en el segundo, mover un poco la mano al hacer clic no empieza otra cosa.
    /// </summary>
    bool DragAsTwoClicks => false;

    /// <summary>Inicio de lo que se está dibujando (mm), para que el recuadro de valores no lo tape.</summary>
    Vec2? Anchor => null;

    /// <summary>Se termina con clic derecho, Intro o doble clic (líneas encadenadas, curvas, piezas).</summary>
    bool UsesFinish => false;

    /// <summary>Admite valores exactos junto al cursor (doble botón o Tab).</summary>
    bool HasPopup => Inputs is not null;

    /// <summary>Se pasa a otra herramienta: se suelta todo, también en las que con Esc van paso a paso hacia atrás.</summary>
    void Leave() => Cancel();
}

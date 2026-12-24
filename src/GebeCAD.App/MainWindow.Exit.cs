using System.Diagnostics;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>
/// Salir de una herramienta (0.52.1), como en AccuMark: una herramienta sigue puesta para usarla varias veces y se deja con «Cancelar» del
/// botón derecho, con «Aceptar» si no queda nada por aceptar, con Esc o pulsando otra vez su botón. Se vuelve a «Seleccionar».
/// </summary>
public partial class MainWindow
{
    /// <summary>Cuándo se eligió la herramienta: un doble clic en su botón la elige, no la elige y la quita.</summary>
    private long toolSince;
    private int resultsShown;

    /// <summary>Clics que ha recibido la herramienta desde que se eligió, desde el último Esc o desde lo último que hizo.</summary>
    private int clicksInTool;
    private int versionSeen;

    /// <summary>Por dónde va la herramienta: si Esc no cambia nada de esto, es que no había nada a medias.</summary>
    private (string Hint, Vec2? Anchor, string PointMode, bool Pinned, bool Typed) StepNow()
    {
        var tool = tools[currentTool];
        return (tool.Hint, tool.Anchor, pointMode, pinned is not null, tool.Inputs?.HasTyped == true);
    }

    /// <summary>Esc y «Cancelar» de la caja de datos: deja sin hacer lo que esté a medias; si no hay nada a medias, sale de la herramienta.</summary>
    internal void StepBack()
    {
        var before = StepNow();
        CancelValues();
        editor.ClearSelection();
        clicksInTool = 0;
        if (StepNow() == before) LeaveTool();
    }

    /// <summary>Sale de la herramienta, con lo que tuviera a medias sin hacer.</summary>
    internal void LeaveTool()
    {
        if (currentTool == "select") return;
        CancelValues();
        ActivateTool("select");
        Surface.Focus();
    }

    /// <summary>Hace lo que se acepta y, si no había nada que aceptar, sale de la herramienta.</summary>
    /// <param name="fromMenu">«Aceptar» del botón derecho sin haber hecho ni un clic: es que se quiere salir, aunque la herramienta pida que se elija algo.</param>
    private void AcceptOrLeave(Action accept, bool fromMenu)
    {
        ((string, Vec2?, string, bool, bool Typed) Step, PatternDocument Doc, int Version, int Results) Now() => (StepNow(), editor.Document, editor.Document.Version, resultsShown);
        var (before, complaints) = (Now(), messagesShown);
        accept();
        if (Now() == before && (messagesShown == complaints || (fromMenu && clicksInTool == 0 && !before.Step.Typed))) LeaveTool();
    }

    /// <summary>La herramienta ha cambiado el patrón: lo siguiente que haga empieza de nuevo.</summary>
    private void NoteChange()
    {
        if (versionSeen == editor.Document.Version) return;
        versionSeen = editor.Document.Version;
        clicksInTool = 0;
    }

    /// <summary>Un botón de la cinta o de la barra rápida. El de la herramienta en uso, que está marcado, la deja.</summary>
    private void PressCommand(string id)
    {
        if (!markerMode && id == currentTool && id != "select" && Stopwatch.GetElapsedTime(toolSince).TotalMilliseconds > 500) LeaveTool();
        else Execute(id);
    }
}

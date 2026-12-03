using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Input;

public enum MouseAction
{
    /// <summary>Botón izquierdo pulsado, en herramientas que actúan al pulsar (seleccionar y arrastrar).</summary>
    Press,

    /// <summary>Clic izquierdo completo (pulsar y soltar), en la posición donde se pulsó.</summary>
    Click,

    /// <summary>Doble clic izquierdo: terminar.</summary>
    DoubleClick,

    /// <summary>Clic derecho completo: terminar / confirmar.</summary>
    Finish,

    /// <summary>Los dos botones a la vez y soltados: abrir los valores exactos en la posición de la primera pulsación.</summary>
    Chord,

    /// <summary>Anular un <see cref="Press"/> ya enviado, porque la pulsación se ha convertido en doble botón.</summary>
    CancelPress,
}

public readonly record struct MouseEvent(MouseAction Action, Vec2 Position);

/// <summary>
/// Interpreta los botones izquierdo y derecho: clic, clic derecho y «los dos a la vez» (como en AccuMark),
/// sin que la primera pulsación de un doble botón deje rastro.
/// </summary>
public sealed class MouseChord
{
    private bool left;
    private bool right;
    private bool chord;
    private bool pressSent;
    private bool swallowLeftUp;
    private bool swallowRightUp;
    private Vec2 first;

    /// <summary>La herramienta actúa al pulsar el izquierdo (seleccionar y arrastrar), no al soltar.</summary>
    public bool ActsOnPress { get; set; }

    public bool IsIdle => !left && !right;

    /// <summary>
    /// Herramientas de dos pasos: pulsar en A y soltar en B (lejos) cuenta como clic en A y clic en B.
    /// </summary>
    public bool DragAsTwoClicks { get; set; }

    /// <summary>Movimiento (en píxeles) a partir del cual pulsar y soltar es arrastrar, no un clic.</summary>
    public const double DragThresholdPx = 6;

    public IReadOnlyList<MouseEvent> LeftDown(Vec2 p, int clickCount)
    {
        if (left) return [];
        left = true;
        if (right)
        {
            if (!swallowRightUp) chord = true;
            return [];
        }
        first = p;
        if (clickCount >= 2)
        {
            swallowLeftUp = true;
            return [new(MouseAction.DoubleClick, p)];
        }
        if (!ActsOnPress) return [];
        pressSent = true;
        return [new(MouseAction.Press, p)];
    }

    public IReadOnlyList<MouseEvent> RightDown(Vec2 p)
    {
        if (right) return [];
        right = true;
        if (!left)
        {
            first = p;
            return [];
        }
        if (swallowLeftUp)
        {
            // Derecho durante un doble clic: no cuenta.
            swallowRightUp = true;
            return [];
        }
        chord = true;
        if (!pressSent) return [];
        pressSent = false;
        return [new(MouseAction.CancelPress, first)];
    }

    public IReadOnlyList<MouseEvent> LeftUp(Vec2 p)
    {
        if (!left) return [];
        left = false;
        if (swallowLeftUp)
        {
            swallowLeftUp = false;
            return [];
        }
        if (chord) return EndChord();
        if (pressSent)
        {
            pressSent = false;
            return [];
        }
        if (DragAsTwoClicks && first.DistanceTo(p) >= DragThresholdPx)
            return [new(MouseAction.Click, first), new(MouseAction.Click, p)];
        return [new(MouseAction.Click, first)];
    }

    public IReadOnlyList<MouseEvent> RightUp(Vec2 p)
    {
        if (!right) return [];
        right = false;
        if (swallowRightUp)
        {
            swallowRightUp = false;
            return [];
        }
        if (chord) return EndChord();
        return [new(MouseAction.Finish, p)];
    }

    /// <summary>Captura perdida o ventana desactivada: volver a reposo sin hacer nada.</summary>
    public void Reset()
    {
        left = right = chord = pressSent = swallowLeftUp = swallowRightUp = false;
    }

    private IReadOnlyList<MouseEvent> EndChord()
    {
        if (left || right) return [];
        chord = false;
        return [new(MouseAction.Chord, first)];
    }
}

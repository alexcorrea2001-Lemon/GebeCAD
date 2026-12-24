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
    private bool dragStarted;
    private bool dragTwo;

    /// <summary>La herramienta actúa al pulsar el izquierdo (seleccionar y arrastrar), no al soltar.</summary>
    public bool ActsOnPress { get; set; }

    public bool IsIdle => !left && !right;

    /// <summary>
    /// Herramientas de dos pasos: pulsar en A y soltar en B (lejos) cuenta como clic en A y clic en B.
    /// Se lee al pulsar: lo que diga después la herramienta no cambia esa pulsación.
    /// </summary>
    public bool DragAsTwoClicks { get; set; }

    /// <summary>Movimiento (en píxeles) a partir del cual pulsar y soltar es arrastrar, no un clic.</summary>
    public const double DragThresholdPx = 6;

    /// <summary>
    /// Por debajo de este tiempo pulsado (ms) es un clic aunque el ratón ya vaya lejos: con la mano rápida se suelta el botón cuando
    /// ya se está de camino al sitio siguiente (0.52.2). Si era un arrastre muy corto, no se pierde nada: falta hacer clic donde acaba.
    /// </summary>
    public const int QuickClickMs = 300;

    /// <summary>
    /// Lo mismo al elegir y arrastrar (un punto, una pieza). Es menos tiempo porque ahí arrastrar es lo normal, y un arrastre a propósito
    /// nunca dura tan poco.
    /// </summary>
    public const int QuickPressMs = 150;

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
        dragTwo = DragAsTwoClicks;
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

    /// <param name="heldMs">Lo que se ha tenido pulsado.</param>
    public IReadOnlyList<MouseEvent> LeftUp(Vec2 p, int heldMs = int.MaxValue)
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
        if (dragStarted)
        {
            // El primer clic ya se mandó al empezar a moverse.
            dragStarted = false;
            return heldMs < QuickClickMs ? [] : [new(MouseAction.Click, p)];
        }
        if (dragTwo && heldMs >= QuickClickMs && first.DistanceTo(p) >= DragThresholdPx)
            return [new(MouseAction.Click, first), new(MouseAction.Click, p)];
        return [new(MouseAction.Click, first)];
    }

    /// <summary>
    /// El ratón se mueve. En las herramientas de dos pasos, en cuanto el izquierdo pulsado se aleja lo
    /// bastante empieza el arrastre: se manda ya el primer clic (para que se vea la vista previa
    /// mientras se arrastra) y el segundo llegará al soltar.
    /// </summary>
    public IReadOnlyList<MouseEvent> Move(Vec2 p)
    {
        if (!left || right || chord || pressSent || swallowLeftUp || dragStarted || !dragTwo) return [];
        if (first.DistanceTo(p) < DragThresholdPx) return [];
        dragStarted = true;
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
        left = right = chord = pressSent = swallowLeftUp = swallowRightUp = dragStarted = dragTwo = false;
    }

    private IReadOnlyList<MouseEvent> EndChord()
    {
        if (left || right) return [];
        chord = false;
        return [new(MouseAction.Chord, first)];
    }
}

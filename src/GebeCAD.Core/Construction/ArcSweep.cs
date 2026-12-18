namespace GebeCAD.Core.Construction;

/// <summary>
/// Giro de un arco por centro que sigue al ratón (0.26): se suma lo que gira el cursor alrededor del centro, así el arco
/// va hacia donde lo llevas (positivo = antihorario, negativo = horario) y pasar por 180° no lo hace saltar.
/// </summary>
public sealed class ArcSweep(double startDeg)
{
    private double last = startDeg;

    public double StartDeg { get; } = startDeg;

    /// <summary>Grados recorridos desde el inicio, de −360 a 360.</summary>
    public double Sweep { get; private set; }

    public double EndDeg => StartDeg + Sweep;

    /// <summary>El cursor está ahora en este ángulo (grados desde la horizontal).</summary>
    public void Follow(double angleDeg)
    {
        var delta = (angleDeg - last) % 360;
        if (delta > 180) delta -= 360;
        else if (delta <= -180) delta += 360;
        Sweep = Math.Clamp(Sweep + delta, -360, 360);
        last = angleDeg;
    }

    /// <summary>Redondea el ángulo a múltiplos de <paramref name="step"/> (Mayús: de 15 en 15°). Con 0, tal cual.</summary>
    public static double Snap(double angleDeg, double step) => step <= 0 ? angleDeg : Math.Round(angleDeg / step) * step;
}

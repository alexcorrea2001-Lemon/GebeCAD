using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Dos formas de ver el escalado de un punto: de salto en salto (cuánto se mueve de una talla a la siguiente, como
/// se guarda) o acumulado desde la talla base (cuánto se ha movido en total en cada talla).
/// </summary>
public static class Grading
{
    /// <summary>Total en cada talla respecto a la base (la base, 0).</summary>
    public static Vec2[] ToTotals(IReadOnlyList<Vec2> steps, SizeTable sizes)
    {
        if (steps.Count != sizes.StepCount) throw new ArgumentException($"La regla necesita un incremento por cada salto de talla ({sizes.StepCount}).");
        var totals = new Vec2[sizes.Count];
        for (var k = sizes.BaseIndex + 1; k < sizes.Count; k++) totals[k] = totals[k - 1] + steps[k - 1];
        for (var k = sizes.BaseIndex - 1; k >= 0; k--) totals[k] = totals[k + 1] - steps[k];
        return totals;
    }

    /// <summary>Saltos a partir de los totales de cada talla (el de la base no cuenta).</summary>
    public static Vec2[] FromTotals(IReadOnlyList<Vec2> totals, SizeTable sizes)
    {
        if (totals.Count != sizes.Count) throw new ArgumentException($"Hace falta un total por talla ({sizes.Count}).");
        var t = totals.Select((v, k) => k == sizes.BaseIndex ? Vec2.Zero : v).ToArray();
        return Enumerable.Range(0, sizes.StepCount).Select(i => t[i + 1] - t[i]).ToArray();
    }

    /// <summary>
    /// Repartir por igual: con el total de la talla más pequeña y el de la más grande, cada salto lleva lo mismo a
    /// cada lado de la base.
    /// </summary>
    public static Vec2[] Distribute(Vec2 smallestTotal, Vec2 largestTotal, SizeTable sizes)
    {
        var below = sizes.BaseIndex;
        var above = sizes.Count - 1 - sizes.BaseIndex;
        var totals = Enumerable.Range(0, sizes.Count).Select(k =>
            k < sizes.BaseIndex ? smallestTotal * ((double)(sizes.BaseIndex - k) / below)
            : k > sizes.BaseIndex ? largestTotal * ((double)(k - sizes.BaseIndex) / above)
            : Vec2.Zero).ToArray();
        return FromTotals(totals, sizes);
    }
}

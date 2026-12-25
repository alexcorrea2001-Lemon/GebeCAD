using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Production;

/// <summary>0.52: repartir una orden en marcadas, como el «Easy Plan» de AccuMark: tallas y cuántas veces se corta cada una, sin pasar de capas ni de prendas.</summary>
public class CutPlanTests
{
    private static IReadOnlyList<PlannedMarker> Plan(int[][] wanted, int? times = null, int? garments = null, double? length = null, double extra = 0, double[]? lengths = null) =>
        CutPlan.Make(wanted, new PlanLimits(times, garments, length, extra), lengths);

    private static int Lays(IEnumerable<PlannedMarker> plan, int? times) => plan.Sum(m => times is { } t ? (m.Repeats + t - 1) / t : 1);

    private static int Made(IEnumerable<PlannedMarker> plan, int color, int item) => plan.Sum(m => m.Garments[item] * m.Times[color]);

    /// <summary>Sale justo lo que se pide y ninguna marcada se pasa de prendas.</summary>
    private static void Right(int[][] wanted, IReadOnlyList<PlannedMarker> plan, int? garments)
    {
        for (var c = 0; c < wanted.Length; c++)
            for (var i = 0; i < wanted[c].Length; i++) Assert.Equal(wanted[c][i], Made(plan, c, i));
        Assert.All(plan, m => Assert.InRange(m.Garments.Sum(), 1, garments ?? int.MaxValue));
        Assert.All(plan, m => Assert.True(m.Repeats > 0));
        Assert.Equal(plan.Count, plan.Select(m => string.Join(",", m.Garments)).Distinct().Count());
    }

    [Fact]
    public void Un_pedido_redondo_sale_en_una_marcada()
    {
        // 40 de la S, 80 de la M y 40 de la L, con 40 capas como mucho: 1 S, 2 M y 1 L, 40 veces.
        var one = Assert.Single(Plan([[40, 80, 40]], times: 40, garments: 6));
        Assert.Equal([1, 2, 1], one.Garments);
        Assert.Equal([40], one.Times);
        // Con más pedido, la misma marcada se tiende más veces.
        one = Assert.Single(Plan([[80, 160, 80]], times: 40, garments: 4));
        Assert.Equal((4, 80), (one.Garments.Sum(), one.Repeats));
    }

    [Fact]
    public void Sin_limites_va_todo_junto()
    {
        var one = Assert.Single(Plan([[3, 5, 0]]));
        Assert.Equal([3, 5, 0], one.Garments);
        Assert.Equal(1, one.Repeats);
        Assert.Empty(Plan([[0, 0]]));
    }

    [Theory]
    [InlineData(new[] { 13, 27, 41, 19 }, 30, 4)]
    [InlineData(new[] { 120, 260, 310, 180, 75 }, 50, 6)]
    [InlineData(new[] { 1, 1, 1 }, 10, 2)]
    [InlineData(new[] { 7 }, 3, 2)]
    [InlineData(new[] { 250, 500, 750, 500, 250 }, 80, 8)]
    [InlineData(new[] { 33, 67, 101, 59, 17, 8 }, 40, 5)]
    public void Sale_justo_lo_que_se_pide(int[] wanted, int times, int garments)
    {
        var plan = Plan([wanted], times, garments);
        Right([wanted], plan, garments);
        // Lo menos que se puede tender es todo el pedido entre lo que cabe en un tendido lleno. Se acepta uno o dos más: los números no siempre cuadran.
        var least = (wanted.Sum() + times * garments - 1) / (times * garments);
        Assert.InRange(Lays(plan, times), least, least + 2);
    }

    [Fact]
    public void Casi_nunca_hay_nada_mejor()
    {
        // Contra la mejor solución buscada una a una, con pedidos pequeños.
        var random = new Random(7);
        var (worse, total) = (0, 0);
        for (var n = 0; n < 60; n++)
        {
            int[] wanted = [random.Next(0, 9), random.Next(0, 9), random.Next(1, 9)];
            var (times, garments) = (random.Next(2, 6), random.Next(2, 5));
            var plan = Plan([wanted], times, garments);
            Right([wanted], plan, garments);
            var best = Best(wanted, times, garments);
            total++;
            var mine = (Lays(plan, times), plan.Count);
            Assert.True(mine.Item1 <= best.Lays + 1, $"{string.Join("/", wanted)} con {times} y {garments}: {mine} y se puede en {best}.");
            if (mine != best) worse++;
        }
        Assert.True(worse <= total / 20, $"{worse} de {total} se pueden mejorar.");
    }

    /// <summary>La mejor, probándolo todo: menos tendidos y, a igualdad, menos marcadas.</summary>
    private static (int Lays, int Markers) Best(int[] wanted, int times, int garments)
    {
        var known = new Dictionary<(int, int, int, int), (int, int)>();
        (int, int) From(int a, int b, int c, int last)
        {
            if (a + b + c == 0) return (0, 0);
            if (known.TryGetValue((a, b, c, last), out var done)) return done;
            var best = (99, 99);
            var id = 0;
            for (var x = 0; x <= Math.Min(a, garments); x++)
                for (var y = 0; y <= Math.Min(b, garments - x); y++)
                    for (var z = 0; z <= Math.Min(c, garments - x - y); z++, id++)
                    {
                        if (x + y + z == 0) continue;
                        for (var t = 1; t * x <= a && t * y <= b && t * z <= c; t++)
                        {
                            var (l, m) = From(a - t * x, b - t * y, c - t * z, 0);
                            var now = (l + (t + times - 1) / times, m + 1);
                            if (now.CompareTo(best) < 0) best = now;
                        }
                    }
            return known[(a, b, c, last)] = best;
        }
        return From(wanted[0], wanted[1], wanted[2], 0);
    }

    [Fact]
    public void Los_colores_se_tienden_juntos_si_llevan_las_mismas_tallas()
    {
        int[][] wanted = [[10, 20, 10], [5, 10, 5]];
        var one = Assert.Single(Plan(wanted, times: 40, garments: 6));
        Assert.Equal([1, 2, 1], one.Garments);
        Assert.Equal([10, 5], one.Times);
        // Si no cuadran, cada color sale con sus tallas.
        wanted = [[12, 30, 9], [4, 4, 20], [0, 7, 0]];
        Right(wanted, Plan(wanted, times: 30, garments: 5), 5);
    }

    [Fact]
    public void El_largo_de_la_mesa_tambien_manda()
    {
        // Cada prenda gasta 1 m; en 2,5 m solo caben dos.
        var plan = Plan([[20, 20, 20]], times: 50, garments: 6, length: 2500, lengths: [1000, 1000, 1000]);
        Right([[20, 20, 20]], plan, 2);
        // Una prenda que ya no cabe sola: se dice, y va sola en su marcada.
        plan = Plan([[5, 5]], length: 800, lengths: [1000, 500]);
        Right([[5, 5]], plan, 1);
    }

    [Fact]
    public void Con_prendas_de_mas_hacen_falta_menos_marcadas()
    {
        int[] wanted = [40, 80, 41];
        var exact = Plan([wanted], times: 50, garments: 4);
        var loose = Plan([wanted], times: 50, garments: 4, extra: 5);
        Right([wanted], exact, 4);
        Assert.True(loose.Count < exact.Count);
        for (var i = 0; i < 3; i++) Assert.InRange(Made(loose, 0, i), wanted[i], (int)(wanted[i] * 1.05));
    }

    [Fact]
    public void Es_inmediato_aunque_el_pedido_sea_grande()
    {
        var random = new Random(3);
        int[][] wanted = [.. Enumerable.Range(0, 5).Select(_ => Enumerable.Range(0, 12).Select(_ => random.Next(0, 400)).ToArray())];
        Plan([[1, 2]], 10, 3); // para no contar el arranque
        // El mejor de varios intentos: con las demás pruebas a la vez, uno suelto puede tardar lo que sea.
        var best = long.MaxValue;
        for (var n = 0; n < 5 && best >= 1500; n++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var plan = Plan(wanted, times: 60, garments: 8);
            best = Math.Min(best, clock.ElapsedMilliseconds);
            Right(wanted, plan, 8);
        }
        Assert.True(best < 1500, $"Tarda {best} ms.");
    }
}

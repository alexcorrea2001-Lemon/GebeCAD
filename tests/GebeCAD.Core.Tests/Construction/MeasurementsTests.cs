using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.17 #8 y #9: medir pieza a pieza, pieza a borde (marcada) y entre dos líneas.</summary>
public class MeasurementsTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public MeasurementsTests() => stack = new UndoStack(doc);

    /// <summary>Pieza cuadrada de 100 con margen de 10 (corte de 120 × 120).</summary>
    private int Square(double x, double y)
    {
        var rect = Construct.Rectangle(new Vec2(x, y), 100, 100);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, null, 10);
        stack.Execute(create);
        return create.CreatedId;
    }

    private int Line(Vec2 a, Vec2 b)
    {
        var c = Construct.Line((null, a), (null, b));
        stack.Execute(c);
        return c.CreatedLineIds[0];
    }

    [Fact]
    public void Pieza_a_pieza_entre_lineas_de_corte()
    {
        var a = Square(0, 0);
        var b = Square(250, 30);
        var (distance, onA, onB) = Measurements.PieceToPiece(doc, a, b);
        // Costura de 0 a 100 y de 250 a 350; corte 10 más fuera: de 110 a 240.
        Assert.Equal(130, distance, 6);
        Assert.Equal(110, onA.X, 6);
        Assert.Equal(240, onB.X, 6);
    }

    [Fact]
    public void Piezas_que_se_tocan_o_se_montan_estan_a_0()
    {
        var a = Square(0, 0);
        var b = Square(50, 50);
        Assert.Equal(0, Measurements.PieceToPiece(doc, a, b).Distance, 9);
    }

    [Fact]
    public void Misma_pieza_no_vale()
    {
        var a = Square(0, 0);
        Assert.Throws<ArgumentException>(() => Measurements.PieceToPiece(doc, a, a));
    }

    [Fact]
    public void Entre_dos_lineas_paralelas()
    {
        var a = Line(new Vec2(0, 0), new Vec2(100, 0));
        var b = Line(new Vec2(20, 40), new Vec2(80, 40));
        var (distance, onA, onB) = Measurements.LineToLine(doc, a, b);
        Assert.Equal(40, distance, 9);
        Assert.Equal(0, onA.Y, 9);
        Assert.Equal(40, onB.Y, 9);
    }

    [Fact]
    public void Entre_dos_lineas_que_se_cruzan_es_0()
    {
        var a = Line(new Vec2(0, 0), new Vec2(100, 0));
        var b = Line(new Vec2(50, -20), new Vec2(50, 20));
        Assert.Equal(0, Measurements.LineToLine(doc, a, b).Distance, 9);
    }

    [Fact]
    public void Pieza_a_borde_en_la_marcada()
    {
        var a = Square(0, 0);
        var b = Square(500, 0);
        var size = doc.Sizes.BaseIndex;
        var marker = new GebeCAD.Core.Markers.Marker(1500, [], new Dictionary<int, int>(),
        [
            new Placement(new MarkerInstance(a, size, 0), new Vec2(300, 200), false, false),
            new Placement(new MarkerInstance(b, size, 0), new Vec2(600, 0), false, false),
        ]);
        var edges = MarkerGeometry.EdgeDistances(doc, marker, 0);
        // Corte de 120: la primera va de x 300 a 420 y de y 200 a 320; la marcada acaba en 720.
        Assert.Equal(200, edges.Bottom, 6);
        Assert.Equal(1180, edges.Top, 6);
        Assert.Equal(300, edges.Start, 6);
        Assert.Equal(300, edges.End, 6);
        var nearest = MarkerGeometry.NearestPiece(doc, marker, 0);
        Assert.Equal(1, nearest!.Value.Index);
        // Esquina con esquina: 180 en horizontal y 80 en vertical.
        Assert.Equal(Math.Sqrt(180 * 180 + 80 * 80), nearest.Value.Distance, 6);
    }

    // ---------- Rapidez (0.52.1) ----------

    /// <summary>Un contorno cualquiera con muchos puntos, como el de una pieza con curvas.</summary>
    private static Vec2[] Blob(Random random, double x, double y, int points)
    {
        var (a, b, c) = (random.NextDouble() * 6, random.Next(2, 6), random.NextDouble() * 0.35);
        return [.. Enumerable.Range(0, points).Select(i => i * 2 * Math.PI / points)
            .Select(t => (t, r: 100 * (1 + c * Math.Sin(b * t + a)))).Select(p => new Vec2(x + p.r * Math.Cos(p.t), y + p.r * 1.5 * Math.Sin(p.t)))];
    }

    /// <summary>La cuenta de siempre: cada punto de una con cada lado de la otra.</summary>
    private static (double Distance, Vec2 OnA, Vec2 OnB) AllWithAll(IReadOnlyList<Vec2> a, bool aClosed, IReadOnlyList<Vec2> b, bool bClosed)
    {
        IReadOnlyList<Vec2> ra = aClosed ? [.. a, a[0]] : a;
        IReadOnlyList<Vec2> rb = bClosed ? [.. b, b[0]] : b;
        var hits = Polyline.Intersections(ra, rb);
        if (hits.Count > 0) return (0, hits[0], hits[0]);
        if (bClosed && Polygon.Contains(b, a[0])) return (0, a[0], a[0]);
        if (aClosed && Polygon.Contains(a, b[0])) return (0, b[0], b[0]);
        var best = (Distance: double.MaxValue, OnA: a[0], OnB: b[0]);
        foreach (var p in a)
            if (Polyline.Closest(rb, p) is var c && c.Distance < best.Distance) best = (c.Distance, p, c.Point);
        foreach (var p in b)
            if (Polyline.Closest(ra, p) is var c && c.Distance < best.Distance) best = (c.Distance, c.Point, p);
        return best;
    }

    [Fact]
    public void La_distancia_sale_igual_que_comparando_todo_con_todo()
    {
        var random = new Random(7);
        for (var n = 0; n < 300; n++)
        {
            var a = Blob(random, 0, 0, random.Next(3, 90));
            var b = Blob(random, random.Next(-420, 420), random.Next(-420, 420), random.Next(3, 90));
            var (aClosed, bClosed) = (random.Next(4) > 0, random.Next(4) > 0);
            var (now, before) = (Measurements.Closest(a, aClosed, b, bClosed), AllWithAll(a, aClosed, b, bClosed));
            Assert.Equal(before.Distance, now.Distance, 9);
            Assert.True(now.OnA.NearlyEquals(before.OnA, 1e-6) && now.OnB.NearlyEquals(before.OnB, 1e-6), $"{n}: {now} y era {before}");
        }
    }

    /// <summary>En la marcada con 240 piezas, elegir una tardaba más de 6 segundos por buscar así la más cercana.</summary>
    [Fact]
    public void Buscar_la_pieza_mas_cercana_no_se_nota()
    {
        var random = new Random(3);
        var one = Blob(random, 0, 0, 700);
        Vec2[][] others = [.. Enumerable.Range(1, 239).Select(i => Blob(random, i % 16 * 260 - 1800, i / 16 * 380 - 2600, 700))];
        // El mejor de varios intentos: con las demás pruebas a la vez, uno suelto puede tardar lo que sea.
        var best = long.MaxValue;
        for (var n = 0; n < 5 && best >= 600; n++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.True(others.Min(o => Measurements.Closest(one, true, o, true).Distance) >= 0);
            best = Math.Min(best, clock.ElapsedMilliseconds);
        }
        Assert.True(best < 600, $"{best} ms");
    }
}

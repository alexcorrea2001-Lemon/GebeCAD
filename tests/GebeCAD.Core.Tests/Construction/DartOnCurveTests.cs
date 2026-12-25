using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>1.0.0: al partir una curva (por ejemplo, con una pinza), el margen de costura no se tuerce en sus puntas ni la línea de corte se cruza.</summary>
public class DartOnCurveTests : LinesFixture
{
    /// <summary>Medio delantero inventado: bajo, costado en curva, sisa, hombro, escote y centro.</summary>
    private static readonly Vec2[] Shape =
        [new(0, 0), new(150, 3), new(292, 16), new(262, 300), new(196, 520), new(238, 716), new(192, 746), new(176, 812), new(194, 890), new(76, 930), new(52, 868), new(0, 836)];

    private (int Piece, IReadOnlyList<int> Lines) Bodice(int way, Vec2[]? side = null)
    {
        Vec2[] sidePoints = side ?? Shape[2..6];
        Vec2[] p = [.. Shape[..2], .. sidePoints, .. Shape[6..]];
        var s = sidePoints.Length;
        int[][] lines = [[0, 1, 2], [.. Enumerable.Range(2, s)], [s + 1, s + 2, s + 3, s + 4], [s + 4, s + 5], [s + 5, s + 6, s + 7], [s + 7, 0]];
        var draw = AddGeometryCommand.WithCorners([.. p.Select(q => new Vec2(way * q.X, q.Y))],
            [.. lines.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, l.Select(VertexRef.New).ToArray(), Array.Empty<int>()))], "x");
        Stack.Execute(draw);
        Stack.Execute(PieceEdits.CreateTrace(Doc, draw.CreatedLineIds, [], null, 10, "Delantero"));
        var id = Doc.Pieces[^1].Id;
        Stack.Execute(new SetSeamCommand(id, Doc.PieceOf(id).EdgeIndexOf(draw.CreatedLineIds[0]), 30));
        return (id, draw.CreatedLineIds);
    }

    /// <summary>La esquina de corte entre el bajo (3 cm) y el costado (1 cm).</summary>
    private Vec2 HemCorner(int piece) => Doc.PieceCutLine(Doc.PieceOf(piece)).MaxBy(p => Math.Abs(p.X) - p.Y);

    /// <summary>Sitios donde la línea de corte se cruza consigo misma.</summary>
    private static List<Vec2> Crossings(IReadOnlyList<Vec2> cut)
    {
        var found = new List<Vec2>();
        for (var i = 0; i < cut.Count; i++)
            for (var j = i + 2; j < cut.Count; j++)
            {
                if (i == 0 && j == cut.Count - 1) continue;
                var (a, b, c, d) = (cut[i], cut[i + 1], cut[j], cut[(j + 1) % cut.Count]);
                if ((b - a).Cross(c - a) * (b - a).Cross(d - a) < -1e-9 && (d - c).Cross(a - c) * (d - c).Cross(b - c) < -1e-9) found.Add(a);
            }
        return found;
    }

    private static double Turn(Vec2 a, Vec2 b) => Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b)) * 180 / Math.PI);

    [Theory]
    [InlineData(628)]
    [InlineData(560)]
    [InlineData(300)]
    [InlineData(90)]
    public void Al_partir_una_curva_su_margen_no_se_tuerce(double along)
    {
        var line = Line([.. Shape[2..6]]);
        var before = Doc.LinePolyline(Doc.LineOf(line));
        Stack.Execute(LineEdits.Split(Doc, line, true, along));
        var (first, second) = (Doc.LinePolyline(Doc.Lines[^2]), Doc.LinePolyline(Doc.Lines[^1]));
        // El margen de cada mitad empieza y acaba a escuadra con la curva de antes de partirla.
        void Square(IReadOnlyList<Vec2> half, double from, double to)
        {
            var seam = SeamOutline.Offsets([half], [10], null, 1)[0];
            foreach (var (at, p, q) in new[] { (from, half[0], seam[0]), (to, half[^1], seam[^1]) })
            {
                Assert.Equal(10, p.DistanceTo(q), 1);
                Assert.InRange(Math.Abs(Turn(Polyline.AtDistance(before, at).Tangent, q - p) - 90), 0, 8);
            }
        }
        Square(first, 0.01, along);
        Square(second, along, Polyline.Length(before) - 0.01);
    }

    [Theory]
    [InlineData(1, 640, DartAxis.Free)]
    [InlineData(-1, 640, DartAxis.Free)]
    [InlineData(1, 640, DartAxis.Square)]
    [InlineData(1, 560, DartAxis.Free)]
    [InlineData(1, 560, DartAxis.Square)]
    [InlineData(-1, 600, DartAxis.Square)]
    public void Con_una_pinza_en_un_costado_curvo_el_corte_no_se_cruza(int way, double y, DartAxis axis)
    {
        var (piece, lines) = Bodice(way);
        var hem = HemCorner(piece);
        Stack.Execute(Darts.Create(Doc, piece, lines[1], new Vec2(way * 222, y), new Vec2(way * 120, 690), 26, 104, 0, DartPress.TowardA, true, axis));
        var cut = Doc.PieceCutLine(Doc.PieceOf(piece));
        Assert.Empty(Crossings(cut));
        // La esquina del bajo sigue donde estaba antes de la pinza.
        Assert.Contains(cut, p => p.DistanceTo(hem) < 1.5);
    }

    [Fact]
    public void Un_patron_guardado_con_la_punta_torcida_tambien_se_corta_bien()
    {
        var hem = HemCorner(Bodice(1).Piece);
        while (Doc.Pieces.Count > 0) Stack.Undo();
        while (Doc.Lines.Count > 0) Stack.Undo();
        // Los puntos que dejaba la pinza antes de la 1.0.0: la curva hace un gancho de 2 mm en cada punta.
        var (piece, _) = Bodice(1, [new(292, 16), new(290.3, 51.2), new(285.2, 126.5), new(277, 206.5), new(262, 300), new(247.9, 350.5), new(228.5, 401.6), new(212.8, 443.1), new(201.8, 479.9),
            new(196, 520), new(197, 567.3), new(201.1, 601.5), new(205.8, 625.3), new(207.1, 630.7)]);
        var cut = Doc.PieceCutLine(Doc.PieceOf(piece));
        Assert.Empty(Crossings(cut));
        Assert.Contains(cut, p => p.DistanceTo(hem) < 1.5);
    }

    [Fact]
    public void Una_esquina_redonda_pequena_no_se_toma_por_una_punta_torcida()
    {
        // Un arco de 1 cm de radio con 5 mm de margen: el corte es otro arco, de 1,5 cm.
        var arc = Enumerable.Range(0, 7).Select(i => new Vec2(10 * Math.Sin(i * Math.PI / 12), 10 - 10 * Math.Cos(i * Math.PI / 12)) + new Vec2(100, 0)).ToArray();
        Vec2[][] edges = [[new(0, 0), new(100, 0)], [.. CatmullRom.Sample(arc)], [new(110, 10), new(110, 100)], [new(110, 100), new(0, 100)], [new(0, 100), new(0, 0)]];
        var cut = SeamOutline.Build(edges, [5, 5, 5, 5, 5]);
        Assert.All(cut.Where(p => p.X > 100.5 && p.Y < 9.5), p => Assert.Equal(15, p.DistanceTo(new Vec2(100, 10)), 1));
    }

    [Theory]
    [InlineData(5, DartAxis.Free)]
    [InlineData(10, DartAxis.Free)]
    [InlineData(10, DartAxis.Square)]
    [InlineData(20, DartAxis.Free)]
    [InlineData(26, DartAxis.Free)]
    [InlineData(40, DartAxis.Square)]
    public void La_pinza_puede_ir_en_cualquier_sitio_del_costado(double width, DartAxis axis)
    {
        foreach (var press in new[] { DartPress.TowardA, DartPress.TowardB })
            for (var y = 60; y <= 690; y += 15)
            {
                var (piece, lines) = Bodice(1);
                var hem = HemCorner(piece);
                var mouth = Polyline.Closest(Doc.LinePolyline(Doc.LineOf(lines[1])), new Vec2(230, y)).Point;
                Stack.Execute(Darts.Create(Doc, piece, lines[1], mouth, mouth + new Vec2(-100, 20), width, 100, 0, press, true, axis));
                var cut = Doc.PieceCutLine(Doc.PieceOf(piece));
                var sew = Doc.PieceSewLine(Doc.PieceOf(piece));
                Assert.True(Crossings(cut).Count == 0, $"El corte se cruza con la pinza a {y} ({press}).");
                Assert.True(cut.Min(p => p.DistanceTo(hem)) < 2, $"La esquina del bajo se mueve con la pinza a {y} ({press}).");
                Assert.True(cut.Where(p => p.Y > 0).All(p => Polyline.Closest([.. sew, sew[0]], p).Distance < 18 + width), $"El corte hace un pico con la pinza a {y} ({press}).");
                while (Doc.Lines.Count > 0) Stack.Undo();
            }
    }
}

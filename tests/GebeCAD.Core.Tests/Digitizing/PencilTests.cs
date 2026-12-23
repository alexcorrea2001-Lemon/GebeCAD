using GebeCAD.Core.Commands;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>0.50: la costura sale de la raya de lápiz, no de meter el margen a un borde cortado a tijera. Y con los puntos justos.</summary>
public class PencilTests
{
    private static (PhotoSession Session, PatternDocument Doc) Made((Vec2[] Outline, (Vec2, Vec2)[] Pencil) piece, Vec2 at)
    {
        var placed = PhotoSample.Placed(piece, at);
        var sample = new PhotoSample { Width = 2200, Height = 1650, Focal = 1290 * 1.375, TiltX = 4, TiltY = -3, Roll = 2, HeightMm = 800, Over = new Vec2(20, 0) }
            .With(placed.Outline, placed.Pencil).WithSheet(new Vec2(-275, 0), 3);
        var session = new PhotoSession(PhotoTests.Shot(sample), new CameraGuess(1290.0 / 1600, 0.01));
        session.Read();
        Assert.Null(session.Problem);
        var stack = new UndoStack(new PatternDocument());
        stack.Execute(PhotoPattern.Create(session.Requests()));
        return (session, stack.Document);
    }

    private static int[] PointsPerLine(PatternDocument doc) => [.. doc.Pieces.Single().Edges.Select(e => doc.LineOf(e.LineId).PointIds.Count).Order()];

    /// <summary>Lo que se separa la costura de la raya, en el peor sitio.</summary>
    private static double Off(PatternDocument doc, Vec2[] pencil)
    {
        var sew = doc.PieceSewLine(doc.Pieces.Single());
        return Math.Max(PhotoTests.Errors(sew, pencil)[^1], PhotoTests.Errors(pencil, sew)[^1]);
    }

    [Fact]
    public void La_costura_cae_en_la_raya_aunque_el_corte_tiemble()
    {
        var piece = PhotoSample.CutByHand(PhotoSample.Facing(), 1.3);
        var (_, doc) = Made(piece, new Vec2(-120, -70));
        Assert.Equal([2, 2, 2, 2, 2, 2, 2], PointsPerLine(doc));
        var off = Off(doc, PhotoSample.Seam(PhotoSample.Facing()));
        Assert.True(off < 0.7, $"{off:0.00} mm");
        // El margen, el de verdad: 1 cm, y 2,5 en el bajo.
        Assert.Equal([10, 10, 10, 10, 10, 10, 25], doc.Pieces.Single().SeamMm.Order());
    }

    [Fact]
    public void Las_curvas_con_los_puntos_justos()
    {
        var piece = PhotoSample.CutByHand(PhotoSample.Front(), 1.2);
        var (_, doc) = Made(piece, new Vec2(-110, -230));
        var counts = PointsPerLine(doc);
        Assert.Equal(6, counts.Length);
        Assert.Equal([2, 2, 2, 2], counts.Take(4));
        // Escote y sisa se dibujaron con 4 puntos: no hacen falta más.
        Assert.All(counts, c => Assert.InRange(c, 2, 4));
        // Solo de la costura a la raya: en las puntas, las rayas se pasan un poco de la esquina, como al trazarlas con regla.
        var off = PhotoTests.Errors(doc.PieceSewLine(doc.Pieces.Single()), PhotoSample.Seam(PhotoSample.Front()))[^1];
        Assert.True(off < 1, $"{off:0.00} mm");
    }

    [Fact]
    public void Un_quiebro_suave_en_la_cintura_y_una_sisa_redonda_cortada_en_esquina()
    {
        var piece = PhotoSample.Waisted();
        var (session, doc) = Made(piece, new Vec2(-120, -210));
        var counts = PointsPerLine(doc);
        // Bajo, dos tramos del centro, arriba, sisa (de una sola línea) y costado.
        Assert.Equal(6, counts.Length);
        Assert.Equal([2, 2, 2, 2, 2], counts.Take(5));
        Assert.InRange(counts[^1], 3, 6);
        var off = Off(doc, [.. piece.Pencil.Select(l => l.Item1)]);
        Assert.True(off < 0.9, $"{off:0.00} mm");
        Assert.Equal(6, session.Pieces[0].Sides.Count);
    }

    [Fact]
    public void Sin_raya_se_sigue_el_borde_y_no_se_siguen_los_temblores()
    {
        var cut = PhotoSample.CutByHand((PhotoSample.Facing().Outline, []), 0.8);
        var (session, doc) = Made(cut, new Vec2(-120, -70));
        Assert.False(session.Pieces[0].MarginSeen);
        Assert.Equal([2, 2, 2, 2, 2, 2, 2], PointsPerLine(doc));
        Assert.True(Off(doc, PhotoSample.Facing().Outline) < 1.6);
    }

    [Fact]
    public void Si_cambias_el_margen_manda_el_borde()
    {
        var (session, _) = Made(PhotoSample.Facing(), new Vec2(-120, -70));
        var piece = session.Pieces[0];
        var before = Math.Abs(Polygon.SignedArea(piece.SewingLine()));
        piece.SetMargin(0, piece.Margins[0], true);
        for (var i = 0; i < piece.Sides.Count; i++) piece.SetMargin(i, 0, false);
        Assert.Equal(Math.Abs(Polygon.SignedArea([.. piece.Sides.SelectMany(s => s.Points.Skip(1))])), Math.Abs(Polygon.SignedArea(piece.SewingLine())), 1.0);
        Assert.True(before < Math.Abs(Polygon.SignedArea(piece.SewingLine())));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(8, 3)]
    [InlineData(25, 4)]
    [InlineData(60, 5)]
    public void Un_arco_lleva_pocos_puntos_y_no_se_separa(double rise, int most)
    {
        Vec2[] arc = [.. Enumerable.Range(0, 201).Select(i => new Vec2(i, rise * Math.Sin(i * Math.PI / 200)))];
        var points = CurvePoints.Fit(arc);
        Assert.InRange(points.Count, 2, most);
        var curve = points.Count == 2 ? points : CatmullRom.Sample(points);
        Assert.True(arc.Max(p => Polyline.Closest(curve, p).Distance) <= CurvePoints.Tolerance(200) + 1e-9);
        Assert.Equal((arc[0], arc[^1]), (points[0], points[^1]));
    }

    [Fact]
    public void Un_doblez_del_papel_no_hace_curva_una_recta_y_un_pico_corto_al_final_es_otro_lado()
    {
        // Lo que se separa de la recta, cada 19 mm, el hombro con su manga en una espalda de verdad: cruza un doblez a los 15 cm y acaba en un pico.
        double[] seen = [0, -0.4, -0.8, -1.4, -2, -2.6, -3, -2.8, -2.1, -3.3, -4.9, -5.6, -5.9, -6.2, -6.6, -6.8, -7.4, -8.4, -9.2, -7.9, 0];
        double Height(double x) => (int)Math.Min(x / 19, 19) is var k ? seen[k] + ((seen[k + 1] - seen[k]) * ((x / 19) - k)) : 0;
        Vec2[] line = [.. Enumerable.Range(0, 381).Select(x => new Vec2(x, Height(x)))];
        Assert.True(CurvePoints.IsStraight(line[..350]));
        Assert.False(CurvePoints.IsStraight(line));
        Assert.InRange(CurvePoints.Bend(line) ?? 0, 340, 365);
    }

    [Fact]
    public void Una_curva_suave_de_verdad_no_se_hace_recta()
    {
        Vec2[] arc = [.. Enumerable.Range(0, 351).Select(x => new Vec2(x, 3.6 * Math.Sin(x * Math.PI / 350)))];
        Assert.False(CurvePoints.IsStraight(arc));
        Assert.Null(CurvePoints.Bend(arc));
    }
}

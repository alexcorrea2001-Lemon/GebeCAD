using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.48: manga base trazada a partir de la sisa («Patronaje industrial textil», pp. 301 a 303).</summary>
public class BaseSleeveTests
{
    private readonly PatternDocument doc = new(new SizeTable(["38", "40", "42"], 1));
    private readonly UndoStack stack;

    public BaseSleeveTests() => stack = new UndoStack(doc);

    /// <summary>Medio cuerpo: bajo, costado, sisa (de la axila al hombro), hombro y centro. <paramref name="way"/> −1, mirando al otro lado; al revés, la sisa va del hombro a la axila.</summary>
    private (int Piece, int Armhole) Body(string name, double x, int way, bool reversed = false, double lying = 0)
    {
        Vec2[] p = [.. new Vec2[] { new(0, 0), new(250, 0), new(255, 420), new(212, 440), new(196, 500), new(208, 640), new(0, 660) }.Select(q => new Vec2(x + way * q.X, q.Y))];
        IReadOnlyList<VertexRef> arm = [.. Enumerable.Range(2, 4).Select(VertexRef.New)];
        if (reversed) arm = [.. arm.Reverse()];
        VertexRef[] Side(int a, int b) => [VertexRef.New(a), VertexRef.New(b)];
        var g = new AddGeometryCommand(p, [(LineKind.Straight, Side(0, 1)), (LineKind.Straight, Side(1, 2)), (LineKind.Curve, arm), (LineKind.Straight, Side(5, 6)), (LineKind.Straight, Side(6, 0))], name);
        stack.Execute(g);
        var create = new CreatePieceCommand(g.CreatedLineIds, name, 10);
        stack.Execute(create);
        stack.Execute(new SetGrainCommand(create.CreatedId, new Vec2(x + way * 100, 100), new Vec2(x + way * 100, 400)));
        if (lying != 0) stack.Execute(PieceMoves.Rotate(doc, create.CreatedId, lying, new Vec2(x, 0)));
        return (create.CreatedId, g.CreatedLineIds[2]);
    }

    private static readonly PieceNaming Plain = new(null, false);

    private PieceEntity Made(ICommand command)
    {
        stack.Execute(command);
        return doc.Pieces[^1];
    }

    private double Len(int line, int size) => doc.ForSize(size).LineLength(doc.LineOf(line));

    private double CapLength(PieceEntity sleeve, int size) => Len(sleeve.Edges[0].LineId, size);

    [Theory]
    [InlineData(SleeveFit.Fitted, 3, 34.8)]
    [InlineData(SleeveFit.Normal, 4, 22.8)]
    [InlineData(SleeveFit.Flat, 5, 15.9)]
    public void El_trazado_sale_con_las_medidas_del_libro(SleeveFit fit, double part, double ease)
    {
        const double armhole = 460;
        var s = BaseSleeve.Shape(armhole, fit, 600, 290);
        // 1–3, el alto de la copa; 3–5 y 3–6, media sisa en diagonal.
        Assert.Equal(armhole / part, s.CapHeight, 6);
        Assert.Equal(armhole / 2, new Vec2(s.Width / 2, s.CapHeight).Length, 6);
        Assert.Equal(46, s.Marks[9].X, 6);
        Assert.Equal(-66, s.Marks[10].X, 6);
        Assert.Equal((s.Marks[8].X + s.Marks[10].X) / 2, s.Marks[12].X, 6);
        Assert.Equal(s.Marks[13].DistanceTo(s.Marks[14]), s.Marks[14].DistanceTo(s.Marks[10]), 6);
        Assert.Equal(23, s.Marks[7].X - s.Marks[15].X, 6);
        Assert.Equal(46, s.Marks[9].DistanceTo(s.Marks[17]), 6);
        Assert.Equal(46, s.Marks[15].DistanceTo(s.Marks[16]), 6);
        Assert.Equal(330, s.CapHeight - s.Marks[4].Y, 6);
        Assert.Equal(290, s.Marks[18].X - s.Marks[19].X, 6);
        Assert.Equal(600, s.CapHeight - s.Marks[18].Y, 6);
        // El embebido, dentro de lo que dice el libro (como mucho 3–3,5 cm).
        Assert.InRange(Polyline.Length(s.Cap) - armhole, ease - 0.3, ease + 0.3);
    }

    [Fact]
    public void La_copa_sale_plana_en_las_axilas_y_arriba()
    {
        var cap = BaseSleeve.Shape(460, SleeveFit.Normal, 600, 290).Cap;
        var top = cap.ToList().FindIndex(p => p.X == 0);
        double Slope(int i) => Math.Abs(Math.Atan2(cap[i + 1].Y - cap[i].Y, cap[i + 1].X - cap[i].X) * 180 / Math.PI);
        Assert.InRange(Slope(0), 0, 4);
        Assert.InRange(Slope(top - 1), 0, 4);
        Assert.InRange(Slope(top), 0, 4);
        Assert.InRange(Slope(cap.Count - 2), 0, 6);
        Assert.Equal(cap.Max(p => p.Y), cap[top].Y, 9);
    }

    [Theory]
    [InlineData(SleeveFit.Fitted, 380)]
    [InlineData(SleeveFit.Fitted, 560)]
    [InlineData(SleeveFit.Normal, 380)]
    [InlineData(SleeveFit.Normal, 560)]
    [InlineData(SleeveFit.Flat, 380)]
    [InlineData(SleeveFit.Flat, 560)]
    public void Se_dibuja_con_once_puntos_y_sigue_el_trazado(SleeveFit fit, double armhole)
    {
        var piece = Made(BaseSleeve.Create(doc, BaseSleeve.Typed(doc, armhole / 2, armhole / 2), Vec2.Zero, new BaseSleeveOptions(fit, 600), Plain));
        var line = doc.LineOf(piece.Edges[0].LineId);
        Assert.Equal(11, line.PointIds.Count);
        var (cap, shape) = (doc.LinePolyline(line), BaseSleeve.Shape(armhole, fit, 600, null));
        var shift = cap[0] - shape.Cap[0];
        Assert.InRange(shape.Cap.Max(p => Polyline.Closest(cap, p + shift).Distance), 0, 1);
        Assert.InRange(Polyline.Length(cap) - Polyline.Length(shape.Cap), -0.5, 0.5);
        // No se abomba por encima de lo más alto ni baja de la línea de la axila.
        Assert.InRange(cap.Max(p => p.Y) - cap[0].Y - shape.CapHeight, 0, 0.3);
        Assert.InRange(cap[0].Y - cap.Min(p => p.Y), 0, 0.3);
    }

    [Fact]
    public void Sale_la_pieza_en_todas_las_tallas_y_con_el_punto_de_abajo_donde_se_pide()
    {
        var (front, f) = Body("Delantero", 0, 1);
        var (back, b) = Body("Espalda", 700, -1);
        stack.Execute(QuickGrade.Make(doc, [front, back], [10, 10], [12, 12], false, default));
        var piece = Made(BaseSleeve.Create(doc, BaseSleeve.Measure(doc, [f], [b]), new Vec2(1000, 0), new BaseSleeveOptions(SleeveFit.Normal, 600) { LengthStepMm = 10, SeamMm = 8 }, Plain));
        Assert.Equal("Manga", piece.Name);
        Assert.Equal(4, piece.Edges.Count);
        Assert.All(piece.SeamMm, m => Assert.Equal(8, m));
        for (var k = 0; k < 3; k++)
        {
            var arm = Len(f, k) + Len(b, k);
            var d = doc.ForSize(k);
            var sew = d.PieceSewLine(d.PieceOf(piece.Id));
            var shape = BaseSleeve.Shape(arm, SleeveFit.Normal, 600 + (k - 1) * 10, null);
            Assert.InRange(CapLength(piece, k) - Polyline.Length(shape.Cap), -0.5, 0.5);
            Assert.InRange(CapLength(piece, k) - arm, 15, 35);
            Assert.InRange(sew.Max(p => p.Y) - sew.Min(p => p.Y) - (600 + (k - 1) * 10), -0.01, 0.2);
            Assert.Equal(shape.Width, sew.Max(p => p.X) - sew.Min(p => p.X), 1);
            // Sin escribirlo, el puño guarda la proporción del dibujo del libro.
            Assert.Equal(shape.Width * 0.72, Len(piece.Edges[2].LineId, k), 1);
        }
        var own = doc.PieceSewLine(piece);
        Assert.Equal(1000, own.Min(p => p.X), 3);
        Assert.Equal(0, own.Min(p => p.Y), 3);
        // Con pocos puntos, y el hilo a lo largo.
        Assert.Equal(11, doc.LineOf(piece.Edges[0].LineId).PointIds.Count);
        Assert.Equal(piece.GrainStart.X, piece.GrainEnd.X, 6);
        // Sin tocar nada de lo que había.
        stack.Undo();
        Assert.Equal(2, doc.Pieces.Count);
    }

    [Fact]
    public void Lleva_la_linea_del_codo_salvo_en_manga_corta()
    {
        var typed = BaseSleeve.Typed(doc, 235, 225);
        var long_ = Made(BaseSleeve.Create(doc, typed, Vec2.Zero, new BaseSleeveOptions(SleeveFit.Normal, 600), Plain));
        var elbow = doc.LineOf(Assert.Single(long_.Internals).LineId);
        Assert.Equal("Codo", elbow.Name);
        Assert.Equal(600 - 330, doc.PointOf(elbow.StartPointId).Position.Y, 6);
        var sew = doc.PieceSewLine(long_);
        foreach (var id in elbow.PointIds) Assert.InRange(Polyline.Closest([.. sew, sew[0]], doc.PointOf(id).Position).Distance, 0, 0.01);
        Assert.Empty(Made(BaseSleeve.Create(doc, typed, new Vec2(800, 0), new BaseSleeveOptions(SleeveFit.Normal, 220), Plain)).Internals);
    }

    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 90)]
    [InlineData(true, true, -90)]
    [InlineData(false, false, 180)]
    public void Los_piquetes_de_la_sisa_pasan_a_la_misma_distancia_de_la_axila(bool frontReversed, bool backReversed, double lying)
    {
        var (front, f) = Body("Delantero", 0, 1, frontReversed, lying);
        var (back, b) = Body("Espalda", 1700, -1, backReversed, lying);
        double From(int line, bool reversed, double mm) => reversed ? Len(line, 1) - mm : mm;
        stack.Execute(new AddNotchCommand(front, f, From(f, frontReversed, 90), type: 2));
        stack.Execute(new AddNotchCommand(back, b, From(b, backReversed, 80)));
        stack.Execute(new AddNotchCommand(back, b, From(b, backReversed, 100)));
        var arm = BaseSleeve.Measure(doc, [f], [b]);
        var piece = Made(BaseSleeve.Create(doc, arm, new Vec2(3000, 0), new BaseSleeveOptions(SleeveFit.Normal, 600), Plain));
        var total = CapLength(piece, 1);
        var at = piece.Notches.Select(n => n.AlongMm).Order().ToArray();
        // Delantero, a la izquierda; el del hombro, en la mitad entre donde acaba cada sisa.
        Assert.Equal(4, at.Length);
        Assert.Equal(90, at[0], 3);
        Assert.Equal((Len(f, 1) + total - Len(b, 1)) / 2, at[1], 1);
        Assert.Equal(total - 100, at[2], 1);
        Assert.Equal(total - 80, at[3], 1);
        Assert.Equal(2, piece.Notches.MinBy(n => n.AlongMm).Type);
    }

    [Fact]
    public void Los_piquetes_siguen_casando_en_las_otras_tallas()
    {
        var (front, f) = Body("Delantero", 0, 1);
        var (back, b) = Body("Espalda", 700, -1);
        stack.Execute(new AddNotchCommand(front, f, 90));
        stack.Execute(QuickGrade.Make(doc, [front, back], [10, 10], [12, 12], false, default));
        var piece = Made(BaseSleeve.Create(doc, BaseSleeve.Measure(doc, [f], [b]), new Vec2(1000, 0), new BaseSleeveOptions(SleeveFit.Normal, 600), Plain));
        for (var k = 0; k < 3; k++)
        {
            var d = doc.ForSize(k);
            Assert.Equal(d.PieceOf(front).Notches[0].AlongMm, d.PieceOf(piece.Id).Notches[0].AlongMm, 2);
            Assert.Equal((Len(f, k) + CapLength(piece, k) - Len(b, k)) / 2, d.PieceOf(piece.Id).Notches[1].AlongMm, 0);
        }
    }

    [Fact]
    public void Con_varias_lineas_y_con_la_axila_cambiada_a_mano()
    {
        var (front, f) = Body("Delantero", 0, 1);
        var (_, b) = Body("Espalda", 700, -1);
        stack.Execute(LineEdits.Split(doc, f, true, 100));
        int[] parts = [.. doc.PieceOf(front).Edges.Select(e => e.LineId).Where(id => doc.LineOf(id).Kind == LineKind.Curve)];
        Assert.Equal(2, parts.Length);
        stack.Execute(new AddNotchCommand(front, parts[1], 30));
        var whole = parts.Sum(p => Len(p, 1));
        Assert.Equal(whole, BaseSleeve.Measure(doc, parts, [b]).Front[1], 6);
        Assert.Equal(130, BaseSleeve.Measure(doc, parts, [b]).FrontNotches[0].Along[1], 0);
        Assert.Equal(130, BaseSleeve.Measure(doc, [.. parts.Reverse()], [b]).FrontNotches[0].Along[1], 0);
        Assert.Equal(whole - 130, BaseSleeve.Measure(doc, parts, [b], otherEnd: true).FrontNotches[0].Along[1], 0);
    }

    [Fact]
    public void Dice_lo_que_no_vale()
    {
        var arm = BaseSleeve.Typed(doc, 235, 225);
        void Bad(string part, Action make) => Assert.Contains(part, Assert.Throws<ArgumentException>(make).Message);
        Bad("largo", () => BaseSleeve.Create(doc, arm, Vec2.Zero, new BaseSleeveOptions(SleeveFit.Normal, 100), Plain));
        Bad("puño", () => BaseSleeve.Create(doc, arm, Vec2.Zero, new BaseSleeveOptions(SleeveFit.Normal, 600) { CuffMm = 5 }, Plain));
        Bad("puño", () => BaseSleeve.Create(doc, arm, Vec2.Zero, new BaseSleeveOptions(SleeveFit.Normal, 600) { CuffMm = 900 }, Plain));
        Bad("sisa", () => BaseSleeve.Typed(doc, 20, 225));
        Bad("espalda", () => BaseSleeve.Measure(doc, [Body("Delantero", 0, 1).Armhole], []));
        var one = doc.PieceOf(doc.Pieces[0].Id).Edges[2].LineId;
        Bad("distintas", () => BaseSleeve.Measure(doc, [one], [one]));
    }

    [Fact]
    public void El_embebido_se_sabe_en_cada_talla()
    {
        var ease = BaseSleeve.Ease(BaseSleeve.Typed(doc, 260, 240), SleeveFit.Fitted);
        Assert.Equal(3, ease.Count);
        Assert.All(ease, e => Assert.InRange(e, 36, 39));
        Assert.True(ease[1] > BaseSleeve.MaxEaseMm);
    }

    [Fact]
    public void En_el_modelo_se_cortan_dos_una_de_cada_mano()
    {
        var piece = Made(BaseSleeve.Create(doc, BaseSleeve.Typed(doc, 235, 225), Vec2.Zero, new BaseSleeveOptions(SleeveFit.Normal, 600), new PieceNaming("Manga larga", true)));
        Assert.Equal("Manga larga", piece.Name);
        Assert.Equal((2, true), (doc.Model.CutOf(piece.Id)!.Quantity, doc.Model.CutOf(piece.Id)!.Pairs));
        stack.Undo();
        Assert.Empty(doc.Pieces);
    }
}

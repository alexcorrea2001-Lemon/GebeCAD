using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>
/// Crear trazo (0.53): calca una pieza nueva de las líneas que se elijan, aunque se crucen y sean de varias piezas. El molde no cambia.
/// </summary>
public class TracingTests : LinesFixture
{
    private static readonly TraceOptions Plain = new([], Fold: false, DrawnIsCut: false, SeamMm: 10);

    private string State() =>
        string.Join(";", Doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", Doc.Lines) + "|" + string.Join(";", Doc.Pieces);

    private TracePick Pick(int line, double x, double y) => new(line, new Vec2(x, y));

    /// <summary>Cuatro rectas que se cruzan y se pasan 20 mm: encierran un cuadro de 100 × 100 en el origen.</summary>
    private TracePick[] Hash()
    {
        var bottom = Line([new(-20, 0), new(120, 0)]);
        var right = Line([new(100, -20), new(100, 120)]);
        var top = Line([new(120, 100), new(-20, 100)]);
        var left = Line([new(0, 120), new(0, -20)]);
        return [Pick(bottom, 50, 0), Pick(right, 100, 50), Pick(top, 50, 100), Pick(left, 0, 50)];
    }

    private PieceEntity Trace(IReadOnlyList<TracePick> picks, TraceOptions? options = null, Vec2 move = default)
    {
        Stack.Execute(Tracing.Create(Doc, picks, options ?? Plain, move));
        return Doc.Pieces[^1];
    }

    private (Vec2 Min, Vec2 Max) Box(PieceEntity p)
    {
        var sew = Doc.PieceSewLine(p);
        return (new Vec2(sew.Min(q => q.X), sew.Min(q => q.Y)), new Vec2(sew.Max(q => q.X), sew.Max(q => q.Y)));
    }

    [Fact]
    public void Lineas_que_se_cruzan_se_recortan_en_el_cruce()
    {
        var picks = Hash();
        var before = State();
        var piece = Trace(picks);
        Assert.Equal(4, piece.Edges.Count);
        Assert.Equal(100 * 100, Area(piece.Id), 3);
        Assert.All(picks, p => Assert.Equal(140, Length(p.LineId), 6));
        Stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Vale_elegirlas_en_cualquier_orden()
    {
        var p = Hash();
        Assert.Equal(100 * 100, Area(Trace([p[2], p[0], p[3], p[1]]).Id), 3);
    }

    [Fact]
    public void La_pieza_nueva_tiene_sus_propias_lineas()
    {
        var (box, lines) = Box();
        var piece = Trace([.. lines.Select(l => new TracePick(l, (Start(l) + End(l)) * 0.5))]);
        Assert.NotEqual(box, piece.Id);
        Assert.All(piece.Edges, e => Assert.DoesNotContain(e.LineId, lines));
        Assert.Empty(piece.Edges.SelectMany(e => Doc.LineOf(e.LineId).PointIds).Intersect(lines.SelectMany(l => Doc.LineOf(l).PointIds)));
        Stack.Execute(new MovePointCommand(Doc.LineOf(lines[0]).StartPointId, new Vec2(-30, -30)));
        Assert.Equal(160 * 100, Area(piece.Id), 3);
    }

    [Fact]
    public void Se_coloca_donde_se_diga()
    {
        var piece = Trace(Hash(), move: new Vec2(300, 40));
        var (min, max) = Box(piece);
        Near(new Vec2(300, 40), min);
        Near(new Vec2(400, 140), max);
    }

    [Fact]
    public void De_varias_piezas_a_la_vez()
    {
        var (_, a) = Box();
        // Otra pieza montada encima, 100 a la derecha: se calca la unión de las dos por arriba y por abajo.
        var rect = Construct.Rectangle(new Vec2(100, 0), 160, 100);
        Stack.Execute(rect);
        Stack.Execute(new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10));
        int At(IEnumerable<int> lines, double x, double y) => lines.MinBy(l => Polyline.Closest(Doc.LinePolyline(Doc.LineOf(l)), new Vec2(x, y)).Distance);
        var across = Line([new(20, -30), new(20, 130)]);
        var piece = Trace([Pick(across, 20, 50), Pick(At(a, 60, 0), 60, 0), Pick(At(rect.CreatedLineIds, 100, 50), 100, 50), Pick(At(a, 60, 100), 60, 100)]);
        Assert.Equal(80 * 100, Area(piece.Id), 3);
    }

    [Fact]
    public void Donde_se_hace_clic_dice_que_trozo_se_queda()
    {
        // Una recta y una curva que la corta dos veces: con la recta por fuera no hay contorno; por dentro, sí.
        var straight = Line([new(-50, 0), new(250, 0)]);
        var curve = Line([new(0, -40), new(100, 90), new(200, -40)]);
        var piece = Trace([Pick(straight, 100, 0), Pick(curve, 100, 90)]);
        Assert.Equal(2, piece.Edges.Count);
        var (min, max) = Box(piece);
        Assert.Equal(0, min.Y, 3);
        Assert.True(max.Y > 89);
    }

    [Fact]
    public void Con_dos_zonas_posibles_se_queda_la_del_clic()
    {
        // Dos verticales más a la derecha: el cuadro es el que toca cada clic, no el grande.
        var p = Hash();
        var far = Line([new(300, -20), new(300, 120)]);
        var near = Line([new(-20, 0), new(320, 0)]);
        var over = Line([new(-20, 100), new(320, 100)]);
        var piece = Trace([Pick(near, 200, 0), Pick(far, 300, 50), Pick(over, 200, 100), p[1]]);
        Assert.Equal(200 * 100, Area(piece.Id), 3);
    }

    [Fact]
    public void Un_hueco_pequeno_se_cierra_y_uno_grande_no()
    {
        int[] Open(double y, double gap) =>
        [
            Line([new(0, y), new(100 - gap, y)]), Line([new(100, y), new(100, y + 100)]),
            Line([new(100, y + 100), new(0, y + 100)]), Line([new(0, y + 100), new(0, y)]),
        ];
        TracePick[] Mid(int[] ids) => [.. ids.Select(l => new TracePick(l, (Start(l) + End(l)) * 0.5))];
        var near = Trace(Mid(Open(0, 0.2)));
        Assert.Equal(4, near.Edges.Count);
        var small = Trace(Mid(Open(300, 3)));
        Assert.Equal(5, small.Edges.Count); // las cuatro y una recta pequeña que cierra
        Assert.Equal(100 * 100, Area(small.Id), 3);
        var wide = Mid(Open(600, 12));
        Assert.Contains("hueco", Assert.Throws<ArgumentException>(() => Tracing.Create(Doc, wide, Plain, default)).Message);
        Assert.Null(Tracing.Find(Doc, wide, out var loose));
        Assert.Equal(2, loose.Count);
        Assert.Contains(loose, p => p.NearlyEquals(new Vec2(88, 600), 0.01));
    }

    [Fact]
    public void Los_extremos_sueltos_se_van_diciendo()
    {
        var p = Hash();
        Tracing.Find(Doc, [p[0]], out var one);
        Assert.Equal(2, one.Count);
        Tracing.Find(Doc, [p[0], p[1]], out var two);
        Assert.Equal(2, two.Count);
        Assert.NotNull(Tracing.Find(Doc, p, out var none));
        Assert.Empty(none);
    }

    [Fact]
    public void Una_linea_de_mas_no_vale()
    {
        var p = Hash();
        var other = Line([new(500, 0), new(600, 0)]);
        Assert.Throws<ArgumentException>(() => Tracing.Create(Doc, [.. p, Pick(other, 550, 0)], Plain, default));
    }

    [Fact]
    public void Las_curvas_conservan_su_forma()
    {
        var curve = Line([new(-20, -30), new(20, 10), new(60, 20), new(100, 8), new(140, -30)]);
        var right = Line([new(100, -20), new(100, 120)]);
        var top = Line([new(120, 100), new(-20, 100)]);
        var left = Line([new(0, 120), new(0, -20)]);
        var piece = Trace([Pick(curve, 50, 20), Pick(right, 100, 50), Pick(top, 50, 100), Pick(left, 0, 50)]);
        var original = Doc.LinePolyline(Doc.LineOf(curve));
        var copy = piece.Edges.Select(e => Doc.LineOf(e.LineId)).Single(l => l.Kind == LineKind.Curve);
        Assert.True(Doc.LinePolyline(copy).Max(q => Polyline.Closest(original, q).Distance) is var off && off < 0.5, $"{off}");
    }

    [Fact]
    public void Con_lineas_de_dentro_y_nombres()
    {
        var p = Hash();
        var inner = Line([new(20, 50), new(80, 50)]);
        Stack.Execute(LineNames.Set(Doc, p[0].LineId, "BAJO"));
        var piece = Trace(p, Plain with { Internals = [inner], Name = "Canesú" }, new Vec2(300, 0));
        Assert.Equal("Canesú", piece.Name);
        var line = Doc.LineOf(Assert.Single(piece.Internals).LineId);
        Assert.NotEqual(inner, line.Id);
        Near(new Vec2(320, 50), Doc.PointOf(line.StartPointId).Position);
        Assert.Contains(piece.Edges, e => Doc.LineOf(e.LineId).Name == "BAJO");
    }

    [Fact]
    public void Lleva_los_margenes_los_piquetes_y_el_hilo_de_donde_sale()
    {
        var (box, lines) = Box(10);
        Stack.Execute(new SetSeamCommand(box, 0, 30));
        Stack.Execute(new AddNotchCommand(box, lines[0], 60));
        Stack.Execute(new AddNotchCommand(box, lines[0], 150));
        Stack.Execute(new SetGrainCommand(box, new Vec2(80, 20), new Vec2(80, 80)));
        var cut = Line([new(120, -20), new(120, 130)]);
        var piece = Trace([Pick(lines[0], 50, 0), Pick(cut, 120, 50), Pick(lines[2], 50, 100), Pick(lines[3], 0, 50)]);
        Assert.Equal(120 * 100, Area(piece.Id), 3);
        var bottom = piece.Edges.ToList().FindIndex(e => Doc.LinePolyline(Doc.LineOf(e.LineId)).All(q => Math.Abs(q.Y) < 1e-6));
        Assert.Equal(30, piece.SeamMm[bottom], 6);
        Assert.Equal(3, piece.SeamMm.Count(s => Math.Abs(s - 10) < 1e-9));
        // El de 60 se queda; el de 150 cae en lo que se ha recortado.
        var notch = Assert.Single(piece.Notches);
        Near(new Vec2(60, 0), Polyline.AtDistance(Doc.LinePolyline(Doc.LineOf(notch.LineId)), notch.AlongMm).Point);
        var grain = piece.GrainEnd - piece.GrainStart;
        Assert.True(Math.Abs(grain.X) < 1e-6 && Math.Abs(grain.Y) > 10);
    }

    [Fact]
    public void Los_cruces_se_escalan_donde_se_cruzan_en_cada_talla()
    {
        Stack.Execute(new SetSizeTableCommand(["38", "40", "42"], 1));
        var p = Hash();
        // La derecha crece 10 hacia la derecha y la de arriba 5 hacia arriba en cada talla.
        void Grow(int line, Vec2 by)
        {
            foreach (var id in Doc.LineOf(line).PointIds) Stack.Execute(new SetGradeCommand(id, [by, by]));
        }
        Grow(p[1].LineId, new Vec2(10, 0));
        Grow(p[2].LineId, new Vec2(0, 5));
        var piece = Trace(p);
        var big = Doc.ForSize(2);
        var sew = big.PieceSewLine(big.PieceOf(piece.Id));
        Assert.Equal(110 * 105, Math.Abs(Polygon.SignedArea(sew)), 2);
        Assert.Contains(sew, q => q.NearlyEquals(new Vec2(110, 105), 0.01));
        Assert.Contains(sew, q => q.NearlyEquals(new Vec2(110, 0), 0.01));
        Assert.Contains(sew, q => q.NearlyEquals(new Vec2(0, 0), 0.01));
    }

    [Fact]
    public void Con_el_lomo_sale_simetrica()
    {
        var p = Hash();
        var piece = Trace([p[3], p[0], p[1], p[2]], Plain with { Fold = true });
        Assert.True(Doc.IsMirrored(piece));
        var whole = Doc.Whole.PieceSewLine(Doc.Whole.PieceOf(piece.Id));
        Assert.Equal(200 * 100, Math.Abs(Polygon.SignedArea(whole)), 2);
    }

    [Fact]
    public void Si_lo_elegido_es_el_corte_la_costura_va_por_dentro()
    {
        var piece = Trace(Hash(), Plain with { DrawnIsCut = true });
        Assert.Equal(80 * 80, Area(piece.Id), 2);
        Assert.Equal(100 * 100, Math.Abs(Polygon.SignedArea(Doc.PieceCutLine(piece))), 2);
    }

    [Fact]
    public void Un_circulo_y_una_recta()
    {
        var circle = Construct.Circle(new Vec2(0, 0), 50);
        Stack.Execute(circle);
        var c = circle.CreatedLineIds;
        var whole = Trace([Pick(c[0], 0, 50), Pick(c[1], 0, -50)]);
        Assert.InRange(Area(whole.Id), Math.PI * 2500 - 20, Math.PI * 2500 + 20);
        var cut = Line([new(-80, 20), new(80, 20)]);
        var cap = Trace([Pick(c[0], 0, 50), Pick(cut, 0, 20)]);
        var (min, max) = Box(cap);
        Assert.Equal(20, min.Y, 2);
        Assert.Equal(50, max.Y, 1);
    }

    [Fact]
    public void El_contorno_sale_como_se_ve()
    {
        var route = Tracing.Find(Doc, Hash(), out _)!;
        Assert.Equal(100 * 100, Math.Abs(Polygon.SignedArea(route.Outline)), 3);
    }

    [Fact]
    public void Sin_nada_elegido_lo_dice() =>
        Assert.Throws<ArgumentException>(() => Tracing.Create(Doc, [], Plain, default));
}

using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.33: cortar y abrir (paralelo, cónico, variable, varias piezas), holgura a lo largo de una línea y pliegues en serie.</summary>
public class FullnessTests : LinesFixture
{
    private bool Has(int piece, double x, double y) =>
        Doc.PieceOf(piece).Edges.SelectMany(e => Doc.LineOf(e.LineId).PointIds).Any(id => Doc.PointOf(id).Position.NearlyEquals(new Vec2(x, y), 0.01));

    private static (Vec2, Vec2) Down(double x) => (new Vec2(x, 100), new Vec2(x, 0));

    [Fact]
    public void Paralela_y_se_elige_el_lado_quieto()
    {
        var (piece, _) = Box();
        Stack.Execute(Fullness.Slash(Doc, [piece], [Down(80)], 20, 20, new Vec2(0, 50), false));
        Assert.Equal(18000, Area(piece), 3);
        Assert.True(Has(piece, 0, 0) && Has(piece, 180, 0) && Has(piece, 180, 100));
        Stack.Undo();
        Stack.Execute(Fullness.Slash(Doc, [piece], [Down(80)], 20, 20, new Vec2(160, 50), false));
        Assert.True(Has(piece, 160, 0) && Has(piece, -20, 0) && Has(piece, -20, 100));
    }

    [Fact]
    public void Conica_gira_en_el_primer_punto_y_abre_en_el_segundo()
    {
        var (piece, _) = Box();
        Stack.Execute(Fullness.Slash(Doc, [piece], [Down(80)], 0, 20, new Vec2(0, 50), false));
        Assert.Equal(16000 + 10 * Math.Sqrt(9900), Area(piece), 3);
        Assert.True(Has(piece, 0, 0) && Has(piece, 80, 100) && Has(piece, 80, 0));
    }

    [Fact]
    public void Varios_cortes_se_abren_desde_la_parte_quieta()
    {
        var (piece, _) = Box();
        Stack.Execute(Fullness.Slash(Doc, [piece], [Down(40), Down(120)], 20, 20, new Vec2(0, 50), false));
        Assert.Equal(20000, Area(piece), 3);
        Assert.True(Has(piece, 0, 0) && Has(piece, 200, 0));
        Stack.Undo();
        Stack.Execute(Fullness.Slash(Doc, [piece], [Down(120), Down(40)], 20, 20, new Vec2(80, 0), false));
        Assert.True(Has(piece, -20, 0) && Has(piece, 180, 0));
        Stack.Undo();
        Stack.Execute(Fullness.Slash(Doc, [piece], [Down(40), Down(120)], 0, 20, new Vec2(0, 50), false));
        Assert.Equal(16000 + 20 * Math.Sqrt(9900), Area(piece), 3);
    }

    [Fact]
    public void A_los_dos_lados_por_igual()
    {
        var (piece, _) = Box();
        Stack.Execute(Fullness.Slash(Doc, [piece], [Down(80)], 20, 20, null, true));
        Assert.True(Has(piece, -10, 0) && Has(piece, 170, 0));
        Stack.Undo();
        Stack.Execute(Fullness.Slash(Doc, [piece], [Down(80)], 0, 20, null, true));
        var ys = Doc.PieceSewLine(Doc.PieceOf(piece));
        Assert.Equal(80, (ys.Min(p => p.X) + ys.Max(p => p.X)) / 2, 6);
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Slash(Doc, [piece], [Down(40), Down(120)], 20, 20, null, true)));
    }

    [Fact]
    public void Varias_piezas_con_un_solo_corte_siguen_casando()
    {
        var (low, _) = Box();
        var rect = Construct.Rectangle(new Vec2(0, 101), 160, 50);
        Stack.Execute(rect);
        var made = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(made);
        var high = made.CreatedId;
        Stack.Execute(Fullness.Slash(Doc, [low, high], [(new Vec2(80, 151), new Vec2(80, 0))], 0, 30, new Vec2(0, 50), false));
        Vec2[] Corners(int id) => [.. Doc.PieceSewLine(Doc.PieceOf(id))];
        // Las dos giran lo mismo y en el mismo sitio: las esquinas que estaban a 1 mm siguen a 1 mm.
        var turn = Affine2.Rotation(new Vec2(80, 151), 2 * Math.Asin(30 / (2 * 151.0)));
        Assert.Contains(Corners(low), p => p.NearlyEquals(turn.Apply(new Vec2(160, 100)), 0.02));
        Assert.Contains(Corners(high), p => p.NearlyEquals(turn.Apply(new Vec2(160, 101)), 0.02));
        Assert.True(Has(low, 0, 0) && Has(high, 0, 151));
    }

    [Fact]
    public void Cortes_que_no_valen()
    {
        var (piece, _) = Box();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Slash(Doc, [piece], [Down(80)], 0, 0, null, false)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Slash(Doc, [piece], [], 10, 10, null, false)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Slash(Doc, [piece], [Down(80), (new Vec2(0, 50), new Vec2(160, 50))], 10, 10, null, false)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Slash(Doc, [piece], [(new Vec2(500, 0), new Vec2(500, 100))], 10, 10, null, false)));
        Assert.Equal(16000, Area(piece), 6);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(-40)]
    public void A_lo_largo_de_la_linea_se_reparte_por_igual(double amount)
    {
        var (piece, l) = Box();
        var corners = (Start(l[3]), End(l[3]));
        Stack.Execute(new AddNotchCommand(piece, l[0], 80));
        Stack.Execute(Fullness.Along(Doc, piece, l[0], l[2], l[3], amount, null, null));
        Assert.InRange(Length(l[0]), 160 + amount - 0.5, 160 + amount + 0.5);
        Assert.InRange(Length(l[2]), 159.5, 160.5);
        Assert.Equal(100, Length(l[1]), 6);
        Assert.Equal(corners, (Start(l[3]), End(l[3])));
        // El otro lado gira lo que se añade entre lo que hay de una línea a otra.
        var side = End(l[1]) - Start(l[1]);
        Assert.Equal(Math.Abs(amount) / 100, Math.Abs(Math.Atan2(side.X, side.Y)), 2);
        Assert.InRange(Doc.PieceOf(piece).Notches[0].AlongMm, (160 + amount) / 2 - 0.5, (160 + amount) / 2 + 0.5);
        Assert.InRange(Doc.LineOf(l[0]).PointIds.Count, 3, 12);
    }

    [Fact]
    public void Desde_un_punto_solo_cambia_de_ahi_al_final()
    {
        var (piece, l) = Box();
        var inner = Line([new(130, 40), new(130, 60)]);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([new InternalLine(inner, false)]));
            return b;
        }));
        Stack.Execute(Fullness.Along(Doc, piece, l[0], l[2], l[3], 20, new Vec2(80, 0), new Vec2(80, 100)));
        Assert.InRange(Length(l[0]), 179.5, 180.5);
        var poly = Doc.LinePolyline(Doc.LineOf(l[0]));
        Assert.All(new[] { 10.0, 40, 70 }, x => Assert.True(Polyline.Closest(poly, new Vec2(x, 0)).Distance < 0.3, $"{x}"));
        Assert.Equal(20, Length(inner), 3);
        Assert.False(Start(inner).NearlyEquals(new Vec2(130, 40), 1));
    }

    [Fact]
    public void Holgura_en_linea_que_no_vale()
    {
        var (piece, l) = Box();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Along(Doc, piece, l[0], l[0], l[3], 20, null, null)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Along(Doc, piece, l[0], l[2], l[0], 20, null, null)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Along(Doc, piece, l[0], l[2], l[3], 0, null, null)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Fullness.Along(Doc, piece, l[0], l[2], l[3], -160, null, null)));
    }

    [Theory]
    [InlineData(PleatKind.Knife, 20)]
    [InlineData(PleatKind.Box, 40)]
    public void Pliegues_en_serie(PleatKind kind, double fabric)
    {
        var (piece, _) = Box();
        Stack.Execute(Pleats.Create(Doc, piece, new Vec2(40, 0), new Vec2(40, 100), kind, PleatReach.EdgeToEdge, 10, null, null, PleatSide.TowardFixed, false,
            count: 3, spacingMm: 30, openSide: new Vec2(160, 50)));
        var p = Doc.PieceOf(piece);
        Assert.Equal(3, p.Pleats.Count);
        Assert.Equal(16000 + 3 * fabric * 100, Area(piece), 3);
        Assert.True(Has(piece, 0, 0) && Has(piece, 160 + 3 * fabric, 0));
        // Entre un pliegue y el siguiente quedan 30 de tela a la vista.
        var starts = p.Pleats.SelectMany(x => new[] { Start(x.LineIds[0]).X, Start(x.LineIds[^1]).X }).Order().ToArray();
        Assert.Equal([40, 40 + fabric, 70 + fabric, 70 + 2 * fabric, 100 + 2 * fabric, 100 + 3 * fabric], starts.Select(x => Math.Round(x, 6)));
    }

    [Fact]
    public void Pliegue_sobre_una_linea_de_dentro()
    {
        var (piece, _) = Box();
        var inner = Line([new(80, 30), new(80, 70)]);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([new InternalLine(inner, false)]));
            return b;
        }));
        var (from, to) = Pleats.AcrossPiece(Doc, piece, inner);
        Near(new(80, 0), from);
        Near(new(80, 100), to);
        Stack.Execute(Pleats.Create(Doc, piece, from, to, PleatKind.Knife, PleatReach.EdgeToEdge, 10, null, null, PleatSide.TowardFixed, false,
            openSide: new Vec2(0, 50), foldLineId: inner));
        Assert.True(Has(piece, 160, 0) && Has(piece, -20, 0));
        Assert.Null(Doc.FindLine(inner));
        Assert.Equal(2, Doc.PieceOf(piece).Internals.Count);
        Assert.Throws<ArgumentException>(() => Stack.Execute(Pleats.Create(Doc, piece, from, to, PleatKind.Knife, PleatReach.EdgeToEdge, 10, null, null,
            PleatSide.TowardFixed, false, count: 2, spacingMm: 0, openSide: new Vec2(0, 50))));
    }
}

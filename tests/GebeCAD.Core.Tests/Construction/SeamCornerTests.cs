using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.31: esquinas del margen. La esquina de las pruebas es la de abajo a la derecha: (160, 0).</summary>
public class SeamCornerTests : LinesFixture
{
    private IReadOnlyList<Vec2> Cut(int piece) => Doc.PieceCutLine(Doc.PieceOf(piece));
    private double CutArea(int piece) => Math.Abs(Polygon.SignedArea(Cut(piece)));

    private void Has(int piece, double x, double y, double tolerance = 0.02) =>
        Assert.True(Cut(piece).Any(p => p.NearlyEquals(new Vec2(x, y), tolerance)), $"Falta ({x}; {y}) en {string.Join(" ", Cut(piece))}");

    private void HasNot(int piece, double x, double y) => Assert.DoesNotContain(Cut(piece), p => p.NearlyEquals(new Vec2(x, y), 0.02));

    private int Corner(int[] lines) => Doc.LineOf(lines[0]).EndPointId;

    /// <summary>Como la caja, pero con el lado derecho abierto hacia fuera: de (160, 0) a (180, 100).</summary>
    private (int Piece, int[] Lines) Flared(double dx = 0)
    {
        var add = new AddGeometryCommand([new(dx, 0), new(dx + 160, 0), new(dx + 180, 100), new(dx, 100)],
            [.. Enumerable.Range(0, 4).Select(i => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % 4)]))], "x");
        Stack.Execute(add);
        var piece = new CreatePieceCommand(add.CreatedLineIds, null, 10);
        Stack.Execute(piece);
        return (piece.CreatedId, [.. add.CreatedLineIds]);
    }

    private static readonly double Side = 10 * Math.Sqrt(1.04); // lo que se separa en horizontal el corte del lado inclinado

    [Fact]
    public void Biselada_corta_de_una_prolongacion_a_la_otra()
    {
        var (piece, lines) = Box();
        Assert.Equal(180 * 120, CutArea(piece), 6);
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Slant));
        Has(piece, 160, -10);
        Has(piece, 170, 0);
        Assert.Equal(180 * 120 - 50, CutArea(piece), 6);
        Stack.Undo();
        Assert.Equal(180 * 120, CutArea(piece), 6);
    }

    [Fact]
    public void Inglete_deja_el_margen_que_se_dice_en_la_esquina()
    {
        var (piece, lines) = Box();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Miter, size: 8));
        var h = 10 * Math.Sqrt(2) - 8;
        Assert.Equal(180 * 120 - h * h, CutArea(piece), 4);
        Assert.Throws<ArgumentException>(() => SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Miter, size: 0));
    }

    [Fact]
    public void Doble_inglete_recorta_cada_lado_y_deja_el_ancho_del_margen_en_la_punta()
    {
        var (piece, lines) = Box();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.DoubleMiter, size: 10, size2: 12));
        Has(piece, 160, -10);
        Has(piece, 160 + 10 / Math.Sqrt(2), -10 / Math.Sqrt(2));
        Has(piece, 170, 2);
        HasNot(piece, 170, -10);
    }

    [Fact]
    public void Pestana_de_un_largo_y_un_ancho()
    {
        var (piece, lines) = Box();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Tab, size: 20, size2: 6, lineId: lines[0]));
        Has(piece, 190, -10);
        Has(piece, 190, -4);
        Has(piece, 170, -4);
        Assert.Equal(180 * 120 + 120, CutArea(piece), 6);
        Stack.Undo();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Tab, size: 20, size2: 0, lineId: lines[1]));
        Has(piece, 170, -30);
        Has(piece, 160, -30);
        Assert.Equal(180 * 120 + 200, CutArea(piece), 6);
    }

    [Fact]
    public void Prolongacion_en_punta()
    {
        var (piece, lines) = Box();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Extension, size: 20, lineId: lines[0]));
        Has(piece, 190, -10);
        Has(piece, 170, 0);
        Assert.Equal(180 * 120 + 100, CutArea(piece), 6);
    }

    [Fact]
    public void Espejo_al_doblar_el_margen_casa_con_el_lado()
    {
        var (piece, lines) = Flared();
        Has(piece, 160 - 2 + Side, -10);
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Mirrored, lineId: lines[0]));
        Has(piece, 160 + 2 + Side, -10);
        Has(piece, 160 + Side, 0);
    }

    [Fact]
    public void Espejo_sobre_la_otra_linea()
    {
        var (piece, lines) = Flared();
        var corner = Doc.LineOf(lines[1]).EndPointId; // (180, 100): doblando por arriba
        Stack.Execute(SeamEdits.Corner(Doc, piece, corner, CornerKind.Mirrored, lineId: lines[2]));
        Has(piece, 180 - 2 + Side, 110);
    }

    [Fact]
    public void Vuelta_pone_espejo_en_los_dos_extremos()
    {
        var (piece, lines) = Flared();
        Stack.Execute(SeamEdits.Turnback(Doc, piece, lines[0], CornerNotch.None, 1));
        Assert.Equal(2, Doc.PieceOf(piece).Style.Corners.Count);
        Has(piece, 160 + 2 + Side, -10);
        Has(piece, -10, -10);
    }

    [Fact]
    public void Marco_abre_la_esquina_hasta_la_costura()
    {
        var (piece, lines) = Box();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Frame));
        Has(piece, 150, -10);
        Has(piece, 170, 10);
        // A escuadra, las dos rectas del marco quedan seguidas y pasan por la esquina de la costura.
        Assert.Equal(180 * 120 - 200, CutArea(piece), 4);
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Frame, size: 5));
        // Con 0,5 cm para coser la unión, el corte se separa eso de la esquina.
        var h = 10 * Math.Sqrt(2) - 5;
        Assert.Equal(180 * 120 - h * h, CutArea(piece), 4);
    }

    [Fact]
    public void Marco_en_una_punta_entra_hasta_la_costura()
    {
        var add = new AddGeometryCommand([new(0, 0), new(100, 0), new(0, 100)],
            [.. Enumerable.Range(0, 3).Select(i => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % 3)]))], "x");
        Stack.Execute(add);
        var piece = new CreatePieceCommand(add.CreatedLineIds, null, 10);
        Stack.Execute(piece);
        Stack.Execute(SeamEdits.Corner(Doc, piece.CreatedId, add.CreatedPointIds[1], CornerKind.Frame));
        Has(piece.CreatedId, 100, 0);
    }

    // ---------- 0.54: sobre, escalón inclinado y espejo recortado ----------

    [Fact]
    public void Sobre_con_margenes_iguales_es_un_marco()
    {
        var (piece, lines) = Flared();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Frame, size: 5));
        var frame = Cut(piece);
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Envelope, size: 5));
        Assert.Equal(frame.Count, Cut(piece).Count);
        foreach (var p in frame) Has(piece, p.X, p.Y);
    }

    [Fact]
    public void Sobre_con_margenes_distintos_va_a_donde_se_juntan_los_dos_bordes_doblados()
    {
        var (piece, lines) = Box();
        Stack.Execute(new SetSeamCommand(piece, 0, 30));
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Envelope));
        // Doblados, los dos bordes se cruzan en (150, 30): los dos cortes, doblados, tienen que ir de la esquina a ese sitio.
        Has(piece, 150, -30);
        Has(piece, 170, 30);
        HasNot(piece, 170, -30);
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Envelope, size: 10));
        var cut = Cut(piece);
        Assert.Equal(10, Polyline.Closest([.. cut, cut[0]], new Vec2(160, 0)).Distance, 4);
    }

    [Theory]
    [InlineData(0, 15)] // vacío: a 45°, tanto como cambia el margen
    [InlineData(40, 40)]
    public void Escalon_inclinado_sube_en_diagonal_por_la_linea_que_cambia(double run, double expected)
    {
        var (piece, lines) = Box();
        Stack.Execute(LineEdits.Split(Doc, lines[0], true, 80));
        var other = Doc.PieceOf(piece).Edges[1].LineId;
        var middle = Doc.LineOf(lines[0]).EndPointId;
        Stack.Execute(SeamEdits.Step(Doc, piece, middle, CornerKind.SlantStep, other, 25, lines[0], CornerNotch.None, 1, run));
        Has(piece, 80, -10);
        Has(piece, 80 + expected, -25);
        HasNot(piece, 80, -25);
        Assert.Equal(180 * 120 + 90 * 15 - expected * 15 / 2, CutArea(piece), 4);
    }

    [Fact]
    public void Escalon_inclinado_hacia_el_otro_lado()
    {
        var (piece, lines) = Box();
        Stack.Execute(LineEdits.Split(Doc, lines[0], true, 80));
        var other = Doc.PieceOf(piece).Edges[1].LineId;
        var middle = Doc.LineOf(lines[0]).EndPointId;
        Stack.Execute(SeamEdits.Step(Doc, piece, middle, CornerKind.SlantStep, other, 25, other, CornerNotch.None, 1, 20));
        Has(piece, 80, -25);
        Has(piece, 60, -10);
    }

    [Fact]
    public void Espejo_recortado_no_sobresale_mas_que_en_el_doblez()
    {
        var (piece, lines) = Flared();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.TrimmedMirror, lineId: lines[0]));
        Has(piece, 160 + Side, 0);
        Has(piece, 160 + Side, -10);
        HasNot(piece, 160 + 2 + Side, -10);
    }

    [Fact]
    public void Espejo_recortado_a_una_medida()
    {
        var (piece, lines) = Flared();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.TrimmedMirror, size: 11, lineId: lines[0]));
        Has(piece, 171, -10);
        Has(piece, 160 + Side, 0);
        // Más corto que el margen del lado: el dobladillo se queda en esa medida.
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.TrimmedMirror, size: 6, lineId: lines[0]));
        Has(piece, 166, -10);
        Has(piece, 166, 0);
        Has(piece, 160 + Side, 0);
    }

    [Fact]
    public void Espejo_recortado_por_la_otra_linea()
    {
        var (piece, lines) = Flared();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.TrimmedMirror, size: 6, lineId: lines[1]));
        var cut = Cut(piece);
        var (p, t) = (new Vec2(160, 0), new Vec2(-20, -100).Normalized());
        // Lo que sale por la prolongación del lado no pasa de 0,6 cm en su margen.
        var n = new Vec2(100, -20).Normalized();
        Assert.All(cut.Where(q => (q - p).Dot(n) > 0.01 && (q - p).Dot(n) < 10.01 && (q - p).Dot(t) > -1), q => Assert.True((q - p).Dot(t) < 6.01, q.ToString()));
    }

    [Fact]
    public void Espejo_recortado_donde_no_sobra_nada_lo_dice()
    {
        var (piece, lines) = Box();
        var e = Assert.Throws<ArgumentException>(() => SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.TrimmedMirror, lineId: lines[0]));
        Assert.Contains("no sobra", e.Message);
    }

    [Fact]
    public void Las_esquinas_nuevas_se_guardan_y_se_abren()
    {
        var (piece, lines) = Flared();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.TrimmedMirror, size: 11, lineId: lines[0]));
        Stack.Execute(SeamEdits.Corner(Doc, piece, Doc.LineOf(lines[2]).EndPointId, CornerKind.Envelope, size: 5));
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(Doc.PieceOf(piece).Style, read.PieceOf(piece).Style);
        Assert.Equal(Cut(piece), read.PieceCutLine(read.PieceOf(piece)));
    }

    [Theory]
    [InlineData(CornerKind.PerpendicularStep)]
    [InlineData(CornerKind.BisectStep)]
    public void Escalon_donde_cambia_el_margen(CornerKind kind)
    {
        var (piece, lines) = Box();
        Stack.Execute(LineEdits.Split(Doc, lines[0], true, 80));
        var other = Doc.PieceOf(piece).Edges[1].LineId;
        var middle = Doc.LineOf(lines[0]).EndPointId;
        Stack.Execute(SeamEdits.Step(Doc, piece, middle, kind, other, 25, perpendicularTo: other, CornerNotch.None, 1));
        Has(piece, 80, -10);
        Has(piece, 80, -25);
        Assert.Equal(180 * 120 + 90 * 15, CutArea(piece), 4);
    }

    [Fact]
    public void Un_escalon_en_una_esquina_cerrada_no_vale()
    {
        var (piece, lines) = Box();
        Assert.Throws<ArgumentException>(() => Stack.Execute(SeamEdits.Step(Doc, piece, Corner(lines), CornerKind.PerpendicularStep, lines[1], 25, lines[1], CornerNotch.None, 1)));
        Assert.Equal(180 * 120, CutArea(piece), 6);
    }

    [Fact]
    public void Cuadrada_acaba_a_escuadra_con_la_linea()
    {
        var (piece, lines) = Flared();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Squared, lineId: lines[0]));
        Has(piece, 160 + Side, 0);
        Has(piece, 160 + Side, -10);
    }

    [Fact]
    public void Casar_cuadrada_termina_igual_que_la_otra_pieza()
    {
        var (first, linesA) = Flared();
        var (second, linesB) = Flared(400);
        // La otra pieza se cose por su lado izquierdo, abajo: esquina (400, 0).
        var corner = Doc.LineOf(linesB[3]).EndPointId;
        Stack.Execute(SeamEdits.Match(Doc, first, Corner(linesA), linesA[0], second, corner, linesB[3], squared: true, CornerNotch.None, 1));
        Has(second, 390, -Side);
        Has(second, 400, -Side);
        // Sigue a la primera: si allí cambia el margen, aquí también.
        Stack.Execute(new SetSeamCommand(first, 1, 20));
        Has(second, 390, -2 * Side);
    }

    [Fact]
    public void Casar_copia_la_forma_de_la_otra_pieza()
    {
        var (first, linesA) = Flared(-600);
        var (second, linesB) = Box();
        // Lado de arriba de la caja, que va de (160, 100) a (0, 100): la esquina es (0, 100).
        var corner = Doc.LineOf(linesB[2]).EndPointId;
        Stack.Execute(SeamEdits.Match(Doc, first, Corner(linesA), linesA[0], second, corner, linesB[2], squared: false, CornerNotch.None, 1));
        Has(second, -(Side - 2), 110);
        HasNot(second, -10, 110);
    }

    [Fact]
    public void Toda_la_pieza()
    {
        var (piece, _) = Box();
        Stack.Execute(SeamEdits.AllCorners(Doc, piece, CornerKind.Slant));
        Assert.Equal(180 * 120 - 200, CutArea(piece), 6);
        Stack.Execute(SeamEdits.AllCorners(Doc, piece, CornerKind.Regular));
        Assert.Equal(180 * 120, CutArea(piece), 6);
        Assert.Empty(Doc.PieceOf(piece).Style.Corners);
    }

    [Fact]
    public void Quitar_y_poner_las_esquinas_sin_perderlas()
    {
        var (piece, _) = Box();
        Stack.Execute(SeamEdits.AllCorners(Doc, piece, CornerKind.Slant));
        Stack.Execute(new SetSeamViewCommand(piece, cornersOff: true, hidden: false));
        Assert.Equal(180 * 120, CutArea(piece), 6);
        Stack.Execute(new SetSeamViewCommand(piece, false, true));
        Assert.Equal(180 * 120 - 200, CutArea(piece), 6);
        Assert.True(Doc.PieceOf(piece).Style.Hidden);
    }

    [Fact]
    public void Sin_margen_o_hacia_dentro_no_hay_esquina_especial()
    {
        var (piece, lines) = Box(0);
        Assert.Throws<ArgumentException>(() => SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Slant));
        var add = new AddGeometryCommand([new(300, 0), new(400, 0), new(350, 40), new(400, 100), new(300, 100)],
            [.. Enumerable.Range(0, 5).Select(i => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % 5)]))], "x");
        Stack.Execute(add);
        var concave = new CreatePieceCommand(add.CreatedLineIds);
        Stack.Execute(concave);
        Assert.Throws<ArgumentException>(() => SeamEdits.Corner(Doc, concave.CreatedId, add.CreatedPointIds[2], CornerKind.Slant));
    }

    [Fact]
    public void Piquetes_de_esquina_perpendicular_y_prolongacion()
    {
        var (piece, lines) = Flared();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Regular, notch: CornerNotch.Perpendicular));
        var outer = Doc.CornerNotches(Doc.PieceOf(piece)).Select(n => n.Outer).ToArray();
        Assert.Equal(2, outer.Length);
        Near(new(160, -10), outer[0]);
        Assert.Equal(10, outer[1].DistanceTo(new Vec2(160, 0)), 6);
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Regular, notch: CornerNotch.Extension));
        outer = [.. Doc.CornerNotches(Doc.PieceOf(piece)).Select(n => n.Outer)];
        Near(new(158, -10), outer[0]);
        Near(new(160 + Side, 0), outer[1]);
        Assert.Single(Doc.PieceOf(piece).Style.Corners);
    }

    [Fact]
    public void Un_piquete_de_esquina_que_cae_en_lo_recortado_no_sale()
    {
        var (piece, lines) = Box();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Frame, notch: CornerNotch.Perpendicular));
        Assert.Empty(Doc.CornerNotches(Doc.PieceOf(piece)));
    }

    [Fact]
    public void Las_esquinas_siguen_al_mover_cortar_lineas_espejar_y_guardar()
    {
        var (piece, lines) = Box();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Slant, notch: CornerNotch.Extension, notchType: 2));
        Stack.Execute(LineEdits.Split(Doc, lines[0], true, 50));
        Assert.Equal(180 * 120 - 50, CutArea(piece), 6);
        Stack.Execute(new AddNotchCommand(piece, lines[2], 30));
        Stack.Execute(PieceMoves.Move(Doc, piece, new Vec2(30, 40)));
        Assert.Equal(180 * 120 - 50, CutArea(piece), 6);
        Stack.Execute(PieceEdits.Mirror(Doc, piece, lines[1]));
        Assert.Equal(180 * 120 - 50, CutArea(Doc.Pieces[1].Id), 4);
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(Doc.Pieces[0].Style, opened.Pieces[0].Style);
        Assert.Equal(180 * 120 - 50, Math.Abs(Polygon.SignedArea(opened.PieceCutLine(opened.Pieces[0]))), 4);
    }

    [Fact]
    public void Al_desdoblar_salen_en_las_dos_mitades()
    {
        var (piece, lines) = Box();
        Stack.Execute(SeamEdits.Corner(Doc, piece, Corner(lines), CornerKind.Slant));
        Stack.Execute(PieceEdits.Unfold(Doc, piece, lines[3]));
        Assert.Equal(340 * 120 - 100, CutArea(piece), 4);
    }
}

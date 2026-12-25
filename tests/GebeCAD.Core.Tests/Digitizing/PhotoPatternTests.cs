using GebeCAD.Core.Commands;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>0.50: del borde del papel a una pieza del patrón, con sus líneas, su margen, sus piquetes y su hilo.</summary>
public class PhotoPatternTests
{
    private static readonly CameraGuess Camera = new(1290.0 / 1600, 0.01);

    private static (PhotoImage Photo, PhotoReading Read) Shot((Vec2[] Outline, (Vec2, Vec2)[] Pencil) piece, Vec2 at)
    {
        var placed = PhotoSample.Placed(piece, at);
        var sample = new PhotoSample { TiltX = 4, TiltY = -3, Roll = 2, HeightMm = 800, Over = new Vec2(20, 0), Glare = (new Vec2(-142, 5), 38, 75) }.With(placed.Outline, placed.Pencil).WithSheet(new Vec2(-275, 0), 3);
        var photo = PhotoTests.Shot(sample);
        return (photo, PhotoReader.Read(photo, new PhotoScale.Sheet(PaperSize.A4), Camera));
    }

    private static readonly Lazy<(PhotoImage Photo, PhotoReading Read)> Facing = new(() => Shot(PhotoSample.Facing(), new Vec2(-120, -70)));
    private static readonly Lazy<(PhotoImage Photo, PhotoReading Read)> Front = new(() => Shot(PhotoSample.Front(), new Vec2(-110, -230)));

    private static UndoStack Stack() => new(new PatternDocument());

    [Fact]
    public void Los_lados_rectos_salen_rectos_y_con_sus_medidas()
    {
        var sides = OutlineSides.Of(Facing.Value.Read.Pieces[0].Outline);
        Assert.Equal(7, sides.Count);
        Assert.All(sides, s => Assert.True(s.IsStraight));
        double[] real = [460.2, 127.3, 77.8, 59.0, 203.1, 315, 140];
        foreach (var r in real) Assert.Contains(sides, s => Math.Abs(s.LengthMm - r) < 1.6);
        // Seguidos: donde acaba uno empieza el otro.
        for (var i = 0; i < 7; i++) Assert.True(sides[i].Points[^1].NearlyEquals(sides[(i + 1) % 7].Points[0]));
    }

    [Fact]
    public void Las_curvas_salen_curvas_y_con_pocos_puntos()
    {
        var sides = OutlineSides.Of(Front.Value.Read.Pieces[0].Outline);
        Assert.Equal(6, sides.Count);
        Assert.Equal(2, sides.Count(s => !s.IsStraight));
        var stack = Stack();
        stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("Delantero", sides, [.. sides.Select(_ => 0.0)])]));
        var piece = stack.Document.Pieces.Single();
        Assert.Equal(6, piece.Edges.Count);
        Assert.All(piece.Edges, e => Assert.InRange(stack.Document.LineOf(e.LineId).PointIds.Count, 2, 7));
        var errors = PhotoTests.Errors(stack.Document.PieceSewLine(piece), PhotoSample.Front().Outline);
        Assert.True(errors[^1] < 1.6, $"{errors[^1]:0.00} mm");
    }

    [Fact]
    public void Se_pueden_unir_y_partir_lados()
    {
        var sides = Sides(Square);
        var split = OutlineSides.Split(sides, 1, new Vec2(303, 90));
        Assert.Equal(5, split.Count);
        Assert.Equal(90, split[1].LengthMm, 6);
        Assert.Equal(110, split[2].LengthMm, 6);
        Assert.Equal(4, OutlineSides.Join(split, 1).Count);
        Assert.True(OutlineSides.Join(split, 1)[1].IsStraight);
        // La última esquina también, y sigue cerrada.
        var joined = OutlineSides.Join(sides, 3);
        Assert.Equal(3, joined.Count);
        for (var i = 0; i < 3; i++) Assert.True(joined[i].Points[^1].NearlyEquals(joined[(i + 1) % 3].Points[0]));
        Assert.Throws<ArgumentException>(() => OutlineSides.Split(sides, 0, new Vec2(2, 0)));
        Assert.Throws<ArgumentException>(() => OutlineSides.Join(OutlineSides.Join(joined, 0), 0));
    }

    [Fact]
    public void Un_lado_se_puede_poner_recto_o_curvo()
    {
        var curve = OutlineSides.Of(Front.Value.Read.Pieces[0].Outline).First(s => !s.IsStraight);
        Assert.Equal(curve.Points[0].DistanceTo(curve.Points[^1]), curve.AsStraight(true).LengthMm, 6);
        Assert.Equal(curve.LengthMm, curve.AsStraight(true).AsStraight(false).LengthMm, 6);
    }

    [Fact]
    public void Mide_el_margen_por_la_raya_de_lapiz()
    {
        var (photo, read) = Facing.Value;
        var sides = OutlineSides.Of(read.Pieces[0].Outline);
        var margins = MarginFinder.Of(photo, read.Plane, sides);
        for (var i = 0; i < sides.Count; i++)
        {
            var bottom = Math.Abs(sides[i].LengthMm - 140) < 3;
            Assert.True(margins[i] is { } m && Math.Abs(m - (bottom ? 25 : 10)) <= 0.5, $"lado de {sides[i].LengthMm:0} mm: {margins[i]}");
        }
    }

    [Fact]
    public void Propone_el_margen_mas_repetido()
    {
        Assert.Equal([10, 10, 25, 10, 10], MarginFinder.Proposed([9.5, 10.5, 25, null, 10])!);
        Assert.Null(MarginFinder.Proposed([null, null]));
    }

    [Fact]
    public void Un_quiebro_suave_es_esquina_y_una_curva_suave_no()
    {
        Vec2[] bent = [new(0, 0), new(200, 0), new(400, 40), new(400, 200), new(0, 200)];
        Assert.Equal(5, OutlineSides.Of(bent).Count);
        Vec2[] arc = [.. Enumerable.Range(0, 41).Select(i => new Vec2(i * 10, -Math.Sin(i * Math.PI / 40) * 12)), new(400, 200), new(0, 200)];
        var sides = OutlineSides.Of(arc);
        Assert.Equal(4, sides.Count);
        Assert.Single(sides, s => !s.IsStraight);
        // Una sisa cerrada (radio 3 cm) también es una curva sola.
        Vec2[] tight = [new(0, 0), new(300, 0), new(300, 100), .. Enumerable.Range(0, 31).Select(i => i * Math.PI / 60).Select(a => new Vec2(230 - (30 * Math.Sin(a)), 130 - (30 * Math.Cos(a)))), new(200, 300), new(0, 300)];
        Assert.Equal(6, OutlineSides.Of(tight).Count(s => s.LengthMm > 0));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    public void El_corte_queda_en_el_borde_del_papel_tambien_en_las_curvas(double margin)
    {
        var sides = OutlineSides.Of(PhotoSample.Front().Outline);
        // Escote corto que arranca recto, como el de una espalda: sus puntos quedaban apretados junto a la esquina.
        Vec2[] neck = [.. Enumerable.Range(0, 31).Select(i => i / 30.0).Select(t => new Vec2(60 * t, 200 + (30 * Math.Pow(t, 4))))];
        TracedSide[] back = [new([new(0, 0), new(0, 200)], true), new(neck, false), new([new(60, 230), new(200, 190)], true), new([new(200, 190), new(200, 0)], true), new([new(200, 0), new(0, 0)], true)];
        foreach (var piece in new[] { sides, back })
        {
            var stack = Stack();
            stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("A", piece, [.. piece.Select(_ => margin)])]));
            var cut = stack.Document.PieceCutLine(stack.Document.Pieces.Single());
            Vec2[] paper = [.. piece.SelectMany(s => s.Points.Skip(1))];
            Assert.True(PhotoTests.Errors(cut, paper)[^1] < 1.2, $"el corte se sale {PhotoTests.Errors(cut, paper)[^1]:0.00} mm del papel");
            Assert.True(PhotoTests.Errors(paper, cut)[^1] < 1.5, $"falta corte: {PhotoTests.Errors(paper, cut)[^1]:0.00} mm");
        }
    }

    [Fact]
    public void Un_borde_con_ondas_no_deja_la_costura_cruzada()
    {
        // Un lado corto con ondas de 1 mm (un reflejo): si se siguieran, al meter el margen la costura haría un nudo.
        Vec2[] waves = [.. Enumerable.Range(0, 27).Select(i => new Vec2(i * 2, i is 0 or 26 ? 0 : 1.1 * Math.Sin(i * 0.9)))];
        TracedSide[] sides = [new(waves, false), new([new(52, 0), new(52, 60)], true), new([new(52, 60), new(0, 60)], true), new([new(0, 60), new(0, 0)], true)];
        var stack = Stack();
        stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("Cuello", sides, [10, 10, 10, 10])]));
        Assert.Empty(PieceCheck.Issues(stack.Document).SelectMany(i => i.Value));
    }

    [Fact]
    public void Un_lado_recto_con_un_bultito_sigue_siendo_recto()
    {
        Vec2[] ring = [new(0, 0), new(60, 0), new(65, -1.4), new(75, -1.4), new(80, 0), new(140, 0), new(140, 200), new(0, 200)];
        Assert.All(OutlineSides.Of(ring), x => Assert.True(x.IsStraight));
        Vec2[] arc = [.. Enumerable.Range(0, 15).Select(i => new Vec2(i * 10, -1.5 * Math.Sin(i * Math.PI / 14))), new(140, 200), new(0, 200)];
        Assert.Single(OutlineSides.Of(arc), x => !x.IsStraight);
    }

    [Fact]
    public void Sin_raya_no_se_inventa_el_margen()
    {
        var (photo, read) = Shot((PhotoSample.Facing().Outline, []), new Vec2(-120, -70));
        Assert.All(MarginFinder.Of(photo, read.Plane, OutlineSides.Of(read.Pieces[0].Outline)), m => Assert.Null(m));
    }

    private static readonly Vec2[] Square = [new(0, 0), new(300, 0), new(300, 200), new(0, 200)];

    private static IReadOnlyList<TracedSide> Sides(params Vec2[] corners) =>
        [.. corners.Select((c, i) => new TracedSide([c, corners[(i + 1) % corners.Length]], true))];

    [Fact]
    public void El_borde_del_papel_es_el_corte_y_la_costura_va_por_dentro()
    {
        var stack = Stack();
        stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("Bolsillo", Sides(Square), [10, 10, 30, 10])]));
        var (doc, piece) = (stack.Document, stack.Document.Pieces.Single());
        Assert.Equal("Bolsillo", piece.Name);
        Assert.Equal(300 * 200, Math.Abs(Polygon.SignedArea(doc.PieceCutLine(piece))), 1e-3);
        Assert.Equal(280 * 160, Math.Abs(Polygon.SignedArea(doc.PieceSewLine(piece))), 1e-3);
        Assert.Contains(30.0, piece.SeamMm);
        stack.Undo();
        Assert.Empty(doc.Pieces);
        Assert.Empty(doc.Points);
        stack.Redo();
        Assert.Single(doc.Pieces);
    }

    [Fact]
    public void Media_pieza_piquetes_e_hilo()
    {
        var stack = Stack();
        stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("Espalda", Sides(Square), [10, 10, 10, 10]) { FoldSide = 3, Notches = [new Vec2(150, 0)], Grain = (new Vec2(40, 30), new Vec2(40, 170)) }]));
        var (doc, piece) = (stack.Document, stack.Document.Pieces.Single());
        Assert.NotEqual(0, piece.MirrorLineId);
        // Entera: 300 a cada lado del lomo.
        var cut = doc.Whole.PieceCutLine(doc.Whole.PieceOf(piece.Id));
        // La flecha del hilo queda tumbada, como en el resto de la app: lo que iba hacia arriba va a la derecha.
        Assert.Equal(0, piece.GrainEnd.Y - piece.GrainStart.Y, 6);
        Assert.Equal(140, piece.GrainEnd.X - piece.GrainStart.X, 6);
        Assert.Equal(600, cut.Max(p => p.Y) - cut.Min(p => p.Y), 1e-3);
        Assert.Equal(200, cut.Max(p => p.X) - cut.Min(p => p.X), 1e-3);
        Assert.Single(piece.Notches);
    }

    [Fact]
    public void Se_ajusta_a_una_medida_real()
    {
        Assert.Equal(1.01, PhotoPattern.Correction(300, 303), 9);
        Assert.Contains("mucho", Assert.Throws<ArgumentException>(() => PhotoPattern.Correction(300, 400)).Message);
        Assert.Throws<ArgumentException>(() => PhotoPattern.Correction(300, 0));
        var sides = Sides(Square).Select(s => s.Scaled(1.01)).ToArray();
        Assert.Equal(303, sides[0].LengthMm, 6);
    }

    [Fact]
    public void Las_piezas_nuevas_no_caen_encima_de_las_que_ya_hay()
    {
        var stack = Stack();
        stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("Una", Sides(Square), [0, 0, 0, 0])]));
        stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("Dos", Sides(Square), [0, 0, 0, 0]), new PhotoPieceRequest("Tres", Sides([.. Square.Select(p => p + new Vec2(500, 0))]), [0, 0, 0, 0])]));
        var boxes = stack.Document.Pieces.Select(p => stack.Document.PieceCutLine(p)).Select(c => (Min: c.Min(v => v.X), Max: c.Max(v => v.X))).OrderBy(b => b.Min).ToArray();
        Assert.Equal(3, boxes.Length);
        Assert.True(boxes[0].Max < boxes[1].Min && boxes[1].Max < boxes[2].Min);
    }

    [Fact]
    public void Donde_el_margen_no_cabe_el_lado_se_queda_sin_el()
    {
        // 1.1.0: antes no dejaba crear la pieza. Una tira de 1,5 cm no admite 1 cm por cada largo.
        var stack = Stack();
        stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("Tira", Sides(new(0, 0), new(300, 0), new(300, 15), new(0, 15)), [10, 10, 10, 10])]));
        var piece = Assert.Single(stack.Document.Pieces);
        Assert.Contains(0, piece.SeamMm);
        Assert.Contains(10, piece.SeamMm);
        Assert.False(PieceCheck.SelfCrossing([.. stack.Document.PieceSewLine(piece), stack.Document.PieceSewLine(piece)[0]]));
    }
}

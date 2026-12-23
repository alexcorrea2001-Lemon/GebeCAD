using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.48: ver solo unas piezas, ocultar líneas, separar, grupos, comparar con antes, piquete doble y caminar contra varias.</summary>
public class ViewAndCheckTests
{
    private readonly PatternDocument doc = new(new SizeTable(["38", "40", "42"], 1));
    private readonly UndoStack stack;

    public ViewAndCheckTests() => stack = new UndoStack(doc);

    /// <summary>Se dibuja lejos y se lleva a su sitio: dos líneas iguales encima no se dejan dibujar.</summary>
    private int Box(string name, double toX, double toY, double w, double h)
    {
        var (x, y) = (5000.0 * (doc.Pieces.Count + 1), 0.0);
        var g = new AddGeometryCommand([new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h)],
            [.. Enumerable.Range(0, 4).Select(i => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % 4)]))], name);
        stack.Execute(g);
        var create = new CreatePieceCommand(g.CreatedLineIds, name, 10);
        stack.Execute(create);
        stack.Execute(PieceMoves.Move(doc, create.CreatedId, new Vec2(toX - x, toY - y)));
        return create.CreatedId;
    }

    private int Edge(int piece, int i) => doc.PieceOf(piece).Edges[i].LineId;

    private (Vec2 Min, Vec2 Max) Cut(int piece)
    {
        var cut = doc.PieceCutLine(doc.PieceOf(piece));
        return (new(cut.Min(p => p.X), cut.Min(p => p.Y)), new(cut.Max(p => p.X), cut.Max(p => p.Y)));
    }

    private bool Apart(int a, int b, double gap)
    {
        var (p, q) = (Cut(a), Cut(b));
        return p.Max.X + gap <= q.Min.X + 1e-6 || q.Max.X + gap <= p.Min.X + 1e-6 || p.Max.Y + gap <= q.Min.Y + 1e-6 || q.Max.Y + gap <= p.Min.Y + 1e-6;
    }

    // ── Ver solo unas piezas ─────────────────────────────────────────────

    [Fact]
    public void Trabajar_en_una_pieza_no_deja_tocar_las_demas()
    {
        var (a, b) = (Box("A", 0, 0, 100, 100), Box("B", 50, 50, 100, 100));
        Assert.Equal(b, doc.PieceAt(new Vec2(75, 75))!.Id);
        doc.FocusOn([a], hideOthers: false);
        Assert.Equal(a, doc.PieceAt(new Vec2(75, 75))!.Id);
        Assert.Null(doc.PieceAt(new Vec2(140, 140)));
        Assert.True(doc.IsOutOfFocus(b));
        Assert.Contains(Edge(b, 0), doc.UntouchableGeometry().Lines);
        Assert.DoesNotContain(Edge(a, 0), doc.UntouchableGeometry().Lines);
        // Se siguen viendo.
        Assert.Empty(doc.HiddenGeometry().Lines);
        doc.FocusOn([], false);
        Assert.False(doc.IsOutOfFocus(b));
        Assert.Empty(doc.UntouchableGeometry().Lines);
    }

    [Fact]
    public void Ver_solo_una_pieza_oculta_las_demas_y_no_cambia_el_patron()
    {
        var (a, b) = (Box("A", 0, 0, 100, 100), Box("B", 200, 0, 100, 100));
        var before = GbcSerializer.Serialize(doc);
        var (changed, seen) = (0, 0);
        doc.Changed += () => changed++;
        doc.ViewChange += () => seen++;
        doc.FocusOn([a], hideOthers: true);
        // No cuenta como un cambio del patrón: no pide guardar.
        Assert.Equal((0, 1), (changed, seen));
        Assert.Equal(4, doc.HiddenGeometry().Lines.Count);
        Assert.Equal(4, doc.HiddenGeometry().Points.Count);
        Assert.Equal([a], doc.PiecesShown.Select(p => p.Id));
        // En la marcada, la orden y al imprimir siguen estando todas.
        Assert.Equal(2, doc.PiecesOnTable.Count());
        Assert.Equal(before, GbcSerializer.Serialize(doc));
        // La copia de cada talla se ve igual.
        Assert.Equal(4, doc.ForSize(0).HiddenGeometry().Lines.Count);
        // Una pieza nueva se ve: se acaba de hacer.
        var c = Box("C", 400, 0, 50, 50);
        Assert.False(doc.IsOutOfFocus(c));
        // Si se borra la única que se veía, vuelven a verse las demás.
        stack.Execute(new DeletePieceCommand(a));
        stack.Execute(new DeletePieceCommand(c));
        Assert.False(doc.IsOutOfFocus(b));
    }

    // ── Ocultar líneas ───────────────────────────────────────────────────

    [Fact]
    public void Ocultar_lineas_y_volver_a_verlas()
    {
        var a = Box("A", 0, 0, 100, 100);
        doc.HideLines([Edge(a, 0), Edge(a, 1)]);
        Assert.Equal(2, doc.HiddenGeometry().Lines.Count);
        // El punto de en medio, que solo es de las dos ocultas, tampoco se ve; los otros sí.
        Assert.Single(doc.HiddenGeometry().Points);
        Assert.Equal(2, doc.HiddenLines.Count);
        // Como en AccuMark, siempre queda a la vista una línea del contorno.
        Assert.Throws<ArgumentException>(() => doc.HideLines([Edge(a, 2), Edge(a, 3)]));
        doc.HideLines([Edge(a, 2)]);
        doc.ShowHiddenLines();
        Assert.Empty(doc.HiddenLines);
        Assert.Empty(doc.HiddenGeometry().Points);
    }

    // ── Separar ──────────────────────────────────────────────────────────

    [Fact]
    public void Separar_deja_las_piezas_sin_montarse_y_se_deshace_de_una_vez()
    {
        int[] all = [Box("A", 0, 0, 200, 300), Box("B", 20, 30, 180, 300), Box("C", 40, 10, 400, 100), Box("D", 100, 100, 60, 60), Box("E", 0, 0, 250, 500)];
        stack.Execute(PiecePlacing.Separate(doc, null));
        foreach (var a in all)
            foreach (var b in all.Where(b => b > a)) Assert.True(Apart(a, b, PiecePlacing.SeparateGapMm), $"{a} y {b}");
        // Empiezan arriba a la izquierda de donde estaban.
        Assert.Equal(-10, all.Min(p => Cut(p).Min.X), 3);
        Assert.Equal(510, all.Max(p => Cut(p).Max.Y), 3);
        // Otra vez ya no hace nada.
        Assert.Contains("ya están separadas", Assert.Throws<ArgumentException>(() => stack.Execute(PiecePlacing.Separate(doc, null))).Message);
        stack.Undo();
        Assert.True(Cut(all[0]).Min.NearlyEquals(new Vec2(-10, -10), 1e-6));
    }

    [Fact]
    public void Separar_no_toca_las_ancladas_y_deja_juntas_las_de_un_grupo()
    {
        var (a, b, c, d) = (Box("A", 0, 0, 100, 100), Box("B", 0, 0, 100, 100), Box("C", 30, 0, 100, 100), Box("D", 0, 0, 100, 100));
        stack.Execute(new AnchorPiecesCommand([a]));
        stack.Execute(PieceGroups.Make(doc, "Cuello", [b, c]));
        var (still, together) = (Cut(a), Cut(c).Min - Cut(b).Min);
        stack.Execute(PiecePlacing.Separate(doc, null));
        Assert.Equal(still, Cut(a));
        Assert.True((Cut(c).Min - Cut(b).Min).NearlyEquals(together, 1e-6));
        Assert.True(Apart(a, b, 10) && Apart(a, c, 10) && Apart(a, d, 10) && Apart(d, b, 10) && Apart(d, c, 10));
        // Solo las que se digan.
        var other = Cut(d);
        stack.Execute(PieceMoves.Move(doc, b, new Vec2(0, 5)));
        stack.Execute(PiecePlacing.Separate(doc, [b, c]));
        Assert.Equal(other, Cut(d));
    }

    // ── Grupos ───────────────────────────────────────────────────────────

    [Fact]
    public void Un_grupo_se_guarda_y_cada_pieza_esta_solo_en_uno()
    {
        var (a, b, c) = (Box("A", 0, 0, 100, 100), Box("B", 200, 0, 100, 100), Box("C", 400, 0, 100, 100));
        stack.Execute(PieceGroups.Make(doc, null, [a, b]));
        Assert.Equal("Grupo 1", doc.GroupOf(a)!.Name);
        Assert.Equal([a, b], PieceGroups.WithMates(doc, [b]));
        Assert.Equal([c], PieceGroups.WithMates(doc, [c]));
        var copy = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal([a, b], copy.GroupOf(b)!.Pieces);
        // B pasa al grupo nuevo; con una sola pieza, el otro deja de ser un grupo.
        stack.Execute(PieceGroups.Make(doc, "Mangas", [b, c]));
        Assert.Equal("Mangas", doc.GroupOf(b)!.Name);
        Assert.Null(doc.GroupOf(a));
        Assert.Single(doc.Groups);
        stack.Undo();
        Assert.Equal("Grupo 1", doc.GroupOf(b)!.Name);
        stack.Execute(PieceGroups.Remove(doc, "Grupo 1"));
        Assert.Empty(doc.Groups);
        Assert.Throws<ArgumentException>(() => PieceGroups.Make(doc, "Uno", [a]));
        // Al borrar una pieza, el grupo de dos se queda sin efecto; al deshacer, vuelve.
        stack.Undo();
        stack.Execute(new DeletePieceCommand(b));
        Assert.Null(doc.GroupOf(a));
        stack.Undo();
        Assert.NotNull(doc.GroupOf(a));
    }

    [Fact]
    public void Lo_que_se_hace_con_una_pieza_lo_hacen_las_de_su_grupo_como_si_fueran_una()
    {
        var (a, b) = (Box("A", 0, 0, 100, 100), Box("B", 200, 0, 100, 100));
        stack.Execute(PieceGroups.Make(doc, null, [a, b]));
        stack.Execute(PieceGroups.Together(doc, a, PieceMoves.Rotate(doc, a, 90, Vec2.Zero)));
        var (pa, pb) = (Cut(a), Cut(b));
        Assert.True(pa.Min.NearlyEquals(new Vec2(-110, -10), 1e-6));
        Assert.True(pb.Min.NearlyEquals(new Vec2(-110, 190), 1e-6));
        stack.Execute(PieceGroups.Together(doc, b, PieceMoves.Flip(doc, b, true, false)));
        Assert.True((Cut(b).Min - pb.Min).NearlyEquals(Vec2.Zero, 1e-6));
        Assert.True((Cut(a).Min - pa.Min).NearlyEquals(Vec2.Zero, 1e-6));
        stack.Undo();
        stack.Undo();
        Assert.True(Cut(b).Min.NearlyEquals(new Vec2(190, -10), 1e-6));
        // Una anclada del grupo no deja mover el grupo.
        stack.Execute(new AnchorPiecesCommand([b]));
        Assert.Throws<ArgumentException>(() => stack.Execute(PieceGroups.Together(doc, a, PieceMoves.Move(doc, a, new Vec2(5, 0)))));
        Assert.True(Cut(a).Min.NearlyEquals(new Vec2(-10, -10), 1e-6));
    }

    // ── Comparar con antes ───────────────────────────────────────────────

    [Fact]
    public void Compara_una_pieza_con_como_estaba()
    {
        var a = Box("A", 0, 0, 200, 100);
        Assert.Null(doc.SnapshotOf(a));
        stack.Execute(PieceCompare.Take(doc, [a], "23/12/2026 18:00"));
        Assert.Equal("23/12/2026 18:00", doc.SnapshotOf(a)!.When);
        Assert.False(PieceCompare.Compare(doc, a).Changed);
        // El lado derecho sale 2 cm.
        var right = doc.LineOf(Edge(a, 1));
        foreach (var id in right.PointIds.ToArray()) stack.Execute(new MovePointCommand(id, new Vec2(20, 0)));
        // Y la pieza se gira y se cambia de sitio: eso no es un cambio de forma.
        stack.Execute(PieceMoves.Rotate(doc, a, 90, new Vec2(30, 30)));
        stack.Execute(PieceMoves.Move(doc, a, new Vec2(500, 40)));
        var r = PieceCompare.Compare(doc, a);
        Assert.True(r.Changed);
        Assert.Equal((600, 640), (Math.Round(r.PerimeterBefore, 6), Math.Round(r.PerimeterNow, 6)));
        Assert.Equal((20000, 22000), (Math.Round(r.AreaBefore, 4), Math.Round(r.AreaNow, 4)));
        Assert.Equal(20, r.Furthest, 6);
        Assert.Equal(4, r.Lines.Count);
        Assert.Equal((200, 220), (Math.Round(r.Lines[0].Before!.Value, 6), Math.Round(r.Lines[0].Now!.Value, 6)));
        Assert.Equal((100, 100, 20), (Math.Round(r.Lines[1].Before!.Value, 6), Math.Round(r.Lines[1].Now!.Value, 6), Math.Round(r.Lines[1].Moved, 6)));
        Assert.Equal(0, r.Lines[3].Moved, 6);
        // Se guarda con el patrón.
        var copy = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(20, PieceCompare.Compare(copy, a).Furthest, 4);
        stack.Execute(PieceCompare.Forget(doc, [a]));
        Assert.Null(doc.SnapshotOf(a));
        stack.Undo();
        Assert.NotNull(doc.SnapshotOf(a));
    }

    [Fact]
    public void Al_comparar_se_ven_las_lineas_nuevas_las_que_ya_no_estan_y_los_piquetes()
    {
        var a = Box("A", 0, 0, 200, 100);
        stack.Execute(new AddNotchCommand(a, Edge(a, 0), 50));
        stack.Execute(PieceCompare.Take(doc, [a], "antes"));
        stack.Execute(LineEdits.Split(doc, Edge(a, 0), true, 120));
        var r = PieceCompare.Compare(doc, a);
        Assert.Equal(5, r.Lines.Count(l => l.Now is not null));
        // Partir una línea por donde pasa no cambia la forma.
        Assert.InRange(r.Furthest, 0, 1e-6);
        Assert.Equal((1, 1), (r.NotchesBefore, r.NotchesNow));
        stack.Execute(new RemoveNotchCommand(a, 0));
        Assert.True(PieceCompare.Compare(doc, a).Changed);
        Assert.Equal((1, 0), (PieceCompare.Compare(doc, a).NotchesBefore, PieceCompare.Compare(doc, a).NotchesNow));
    }

    // ── Piquete doble ────────────────────────────────────────────────────

    [Fact]
    public void Piquete_doble_repartido_a_los_dos_lados()
    {
        var a = Box("A", 0, 0, 200, 100);
        stack.Execute(NotchPlacing.Add(doc, a, new Notch(Edge(a, 0), 80, Type: 2), doubleGapMm: 10, touching: false));
        Assert.Equal([75.0, 85.0], doc.PieceOf(a).Notches.Select(n => n.AlongMm));
        Assert.All(doc.PieceOf(a).Notches, n => Assert.Equal(2, n.Type));
        stack.Undo();
        Assert.Empty(doc.PieceOf(a).Notches);
        Assert.Throws<ArgumentException>(() => NotchPlacing.Add(doc, a, new Notch(Edge(a, 0), 3), 10, false));
        Assert.Throws<ArgumentException>(() => NotchPlacing.Add(doc, a, new Notch(Edge(a, 0), 0, Bisector: true), 10, false));
    }

    [Fact]
    public void Piquete_a_la_vez_en_las_piezas_que_se_tocan()
    {
        var (a, b, c) = (Box("A", 0, 0, 200, 100), Box("B", 50, 300, 200, 50), Box("C", 0, 500, 100, 100));
        // B, pegada por debajo de A.
        stack.Execute(PieceMoves.Move(doc, b, new Vec2(0, -350)));
        stack.Execute(NotchPlacing.Add(doc, a, new Notch(Edge(a, 0), 80), 10, touching: true));
        Assert.Equal(2, doc.PieceOf(a).Notches.Count);
        var two = doc.PieceOf(b).Notches;
        Assert.Equal(2, two.Count);
        var line = doc.LinePolyline(doc.LineOf(two[0].LineId));
        Assert.Equal([75.0, 85.0], two.Select(n => Math.Round(Polyline.AtDistance(line, n.AlongMm).Point.X, 6)).Order());
        Assert.Empty(doc.PieceOf(c).Notches);
        // Otra vez en el mismo sitio, no se repiten en la otra.
        stack.Execute(new RemoveNotchCommand(a, 0));
        stack.Execute(NotchPlacing.Add(doc, a, new Notch(Edge(a, 0), 75), 0, touching: true));
        Assert.Equal(2, doc.PieceOf(b).Notches.Count);
    }

    // ── Caminar contra varias ────────────────────────────────────────────

    /// <summary>La costura empezando por la izquierda (o por la derecha).</summary>
    private CurvePart From(int line, bool right = false) => SeamWalk.StartingNear(doc, line, new Vec2(right ? 1e5 : -1e5, 0));

    [Fact]
    public void Caminar_contra_dos_piezas_seguidas_y_sus_piquetes()
    {
        // Dos cuerpos con su lado de arriba (100 y 80) y una tira de 190 que se cose a los dos.
        var (a, b, strip) = (Box("A", 0, 0, 100, 60), Box("B", 100, 0, 80, 60), Box("Tira", 0, 300, 190, 40));
        stack.Execute(new AddNotchCommand(a, Edge(a, 2), 70));
        stack.Execute(new AddNotchCommand(b, Edge(b, 2), 50));
        stack.Execute(new AddNotchCommand(strip, Edge(strip, 0), 30));
        stack.Execute(new AddNotchCommand(strip, Edge(strip, 0), 132));
        var walk = SeamWalk.Of(doc, new WalkSide([From(Edge(a, 2)), From(Edge(b, 2))]), new WalkSide([From(Edge(strip, 0))]));
        Assert.Equal((180, 190), (Math.Round(walk.Still.Length, 6), Math.Round(walk.Moving.Length, 6)));
        Assert.Equal([100.0], walk.Still.Joints.Select(j => Math.Round(j, 6)));
        // A 30 hay piquete en las dos, y el otro no casa por 2 mm.
        Assert.Equal([30.0, 130.0], walk.Still.Notches.Select(n => Math.Round(n, 6)));
        Assert.Equal([30.0, 132.0], walk.Moving.Notches.Select(n => Math.Round(n, 6)));
        // La tira queda por encima, con su lado de abajo pegado a los de arriba.
        foreach (var s in new[] { 0.0, 40, 100, 150, 180 })
        {
            var t = walk.Place(s);
            Assert.True(t.Apply(walk.Moving.At(s).Point).NearlyEquals(walk.Still.At(s).Point, 1e-6));
            var middle = t.Apply(new Vec2(95, 320));
            Assert.True(middle.Y > 60, $"a {s}: {middle}");
        }
    }

    [Fact]
    public void Las_piezas_se_unen_por_donde_se_diga_aunque_se_toquen_por_otro_sitio()
    {
        // Como una sisa: las dos piezas se tocan por el medio, pero se cosen por las otras puntas.
        var (a, b) = (Box("A", 0, 0, 100, 60), Box("B", 100, 0, 80, 60));
        stack.Execute(new AddNotchCommand(a, Edge(a, 2), 70));
        var side = SeamWalk.Side(doc, new WalkSide([From(Edge(a, 2), right: true), From(Edge(b, 2), right: true)]));
        Assert.True(side.At(0).Point.NearlyEquals(new Vec2(100, 60), 1e-6));
        Assert.True(side.At(99.999).Point.NearlyEquals(new Vec2(0, 60), 0.01));
        Assert.True(side.At(100).Point.NearlyEquals(new Vec2(180, 60), 1e-6));
        Assert.Equal([70.0], side.Notches.Select(n => Math.Round(n, 6)));
        Assert.Equal(130, side.Closest(new Vec2(150, 61)), 6);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void La_que_camina_queda_siempre_por_fuera_y_si_hace_falta_se_voltea(bool first, bool second)
    {
        var (a, b) = (Box("A", 0, 0, 100, 60), Box("B", 300, 0, 100, 60));
        var walk = SeamWalk.Of(doc, new WalkSide([From(Edge(a, 2), first)]), new WalkSide([From(Edge(b, 2), second)]));
        for (var s = 0.0; s <= 100; s += 25) Assert.True(walk.Place(s).Apply(new Vec2(350, 30)).Y > 60);
    }

    [Fact]
    public void Los_pliegues_no_cuentan_al_caminar()
    {
        var a = Box("A", 0, 0, 300, 200);
        stack.Execute(Pleats.Create(doc, a, new Vec2(150, 200), new Vec2(150, 0), PleatKind.Knife, PleatReach.EdgeToEdge, 20, null, null, PleatSide.TowardFixed, false));
        CurvePart[] top = [.. doc.PieceOf(a).Edges.Where(e => doc.LinePolyline(doc.LineOf(e.LineId)).All(p => p.Y > 199)).Select(e => new CurvePart(e.LineId, e.Reversed))];
        Assert.Equal(340, top.Sum(p => doc.LineLength(doc.LineOf(p.LineId))), 3);
        Assert.Equal(300, SeamWalk.Side(doc, new WalkSide(top)).Length, 3);
        Assert.Equal(340, SeamWalk.Side(doc, new WalkSide(top, SkipPleats: false)).Length, 3);
    }

    [Fact]
    public void Ajustar_el_final_deja_las_dos_costuras_iguales()
    {
        var (a, b, strip) = (Box("A", 0, 0, 100, 60), Box("B", 100, 0, 80, 60), Box("Tira", 0, 300, 190, 40));
        var (still, moving) = (new WalkSide([From(Edge(a, 2)), From(Edge(b, 2))]), new WalkSide([From(Edge(strip, 0))]));
        stack.Execute(SeamWalk.MatchEnd(doc, still, moving, changeMoving: true));
        Assert.Equal(180, SeamWalk.Side(doc, moving).Length, 4);
        Assert.Equal(180, SeamWalk.Side(doc, still).Length, 4);
        // Se mueve el final, no el principio.
        Assert.True(SeamWalk.Side(doc, moving).At(0).Point.NearlyEquals(new Vec2(0, 300), 1e-6));
        stack.Undo();
        stack.Execute(SeamWalk.MatchEnd(doc, still, moving, changeMoving: false));
        Assert.Equal(190, SeamWalk.Side(doc, still).Length, 4);
        Assert.Equal(100, doc.LineLength(doc.LineOf(Edge(a, 2))), 4);
        Assert.Contains("ya miden lo mismo", Assert.Throws<ArgumentException>(() => SeamWalk.MatchEnd(doc, still, moving, true)).Message);
    }
}

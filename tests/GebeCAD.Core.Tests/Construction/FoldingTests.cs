using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.38: plegar una pieza como si fuera papel, para comprobarla. La pieza no cambia: solo se ve plegada hasta que se despliega.</summary>
public class FoldingTests : LinesFixture
{
    private FoldedView View(int piece, PatternDocument? doc = null)
    {
        doc ??= Doc;
        return FoldedView.Of(doc, doc.PieceOf(piece)) ?? throw new Xunit.Sdk.XunitException("la pieza no se ve plegada");
    }

    private static Vec2[] All(FoldedView v, FoldedPart part) => [.. v.Lines.Where(l => l.Part == part).SelectMany(l => l.Points)];

    private static FoldPoint At(double x, double y) => new(new Vec2(x, y));

    private int Inner(int piece, params Vec2[] v)
    {
        var id = Line(v);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            var p = d.PieceOf(piece);
            b.ReplacedPieces.Add(p.WithInternals([.. p.Internals, new InternalLine(id, false)]));
            return b;
        }));
        return id;
    }

    private int PointAt(int piece, double x, double y) =>
        Doc.PieceOf(piece).Edges.SelectMany(e => Doc.LineOf(e.LineId).PointIds).First(id => Doc.PointOf(id).Position.NearlyEquals(new Vec2(x, y), 0.01));

    /// <summary>«Line Fold»: por una línea de dentro, que se alarga sola hasta el borde. El lado que se toca pasa por encima del otro.</summary>
    [Fact]
    public void Por_una_linea_de_dentro()
    {
        var (piece, _) = Box();
        var line = Inner(piece, new(80, 20), new(80, 80));
        var before = Doc.PieceOf(piece);
        var text = GbcSerializer.Serialize(Doc);
        Stack.Execute(Folding.ByLine(Doc, piece, line, new Vec2(150, 50)));
        // La pieza es la misma: ni un punto se ha movido.
        Assert.Same(before, Doc.PieceOf(piece));
        Assert.Equal(16000, Area(piece), 6);
        var v = View(piece);
        Assert.Equal(2, v.Panels.Count);
        Near(new Vec2(0, 0), v.Points[PointAt(piece, 160, 0)]);
        Near(new Vec2(0, 100), v.Points[PointAt(piece, 160, 100)]);
        Assert.DoesNotContain(PointAt(piece, 0, 0), v.Points.Keys);
        Assert.True(All(v, FoldedPart.Contour).Max(p => p.X) < 80.01);
        Assert.True(All(v, FoldedPart.Cut).Max(p => p.X) < 80.01);
        var fold = Assert.Single(v.FoldLines);
        Assert.Equal(100, fold.A.DistanceTo(fold.B), 0.01);
        Assert.Equal(80, fold.A.X, 0.01);
        Stack.Undo();
        Assert.Null(Doc.FoldOf(piece));
        Assert.Null(FoldedView.Of(Doc, Doc.PieceOf(piece)));
        Assert.Equal(text, GbcSerializer.Serialize(Doc));
    }

    [Fact]
    public void Por_el_hilo()
    {
        var (piece, _) = Box();
        Stack.Execute(new SetGrainCommand(piece, new Vec2(20, 50), new Vec2(140, 50)));
        Stack.Execute(Folding.ByGrain(Doc, piece, new Vec2(80, 90)));
        var v = View(piece);
        Near(new Vec2(0, 0), v.Points[PointAt(piece, 0, 100)]);
        Assert.True(All(v, FoldedPart.Contour).Max(p => p.Y) < 50.01);
    }

    /// <summary>«Line to Line»: el doblez queda justo en medio, para ver si dos lados casan.</summary>
    [Fact]
    public void Linea_con_linea()
    {
        var (piece, l) = Box();
        Stack.Execute(Folding.LineToLine(Doc, piece, l[3], l[1], new Vec2(155, 50)));
        var v = View(piece);
        Near(new Vec2(0, 0), v.Points[PointAt(piece, 160, 0)]);
        Assert.Equal(80, Assert.Single(v.FoldLines).A.X, 0.01);
        Stack.Undo();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Folding.LineToLine(Doc, piece, l[1], l[1], new Vec2(155, 50))));
    }

    /// <summary>«Match Points»: el primero se queda quieto y el segundo va encima de él.</summary>
    [Fact]
    public void Punto_con_punto()
    {
        var (piece, _) = Box();
        var (stay, move) = (PointAt(piece, 0, 0), PointAt(piece, 160, 100));
        Stack.Execute(Folding.MatchPoints(Doc, piece, new(new Vec2(0, 0), stay), new(new Vec2(160, 100), move)));
        var v = View(piece);
        Near(new Vec2(0, 0), v.Points[move]);
        Assert.DoesNotContain(stay, v.Points.Keys);
        Assert.Throws<ArgumentException>(() => Stack.Execute(Folding.MatchPoints(Doc, piece, At(0, 0), At(100, 0)))); // ya está plegada
        Stack.Undo();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Folding.MatchPoints(Doc, piece, At(10, 10), At(10, 10))));
    }

    /// <summary>«Perim Pt Fold»: una esquina, por la recta entre dos puntos del borde.</summary>
    [Fact]
    public void Por_dos_puntos_del_borde()
    {
        var (piece, _) = Box();
        Stack.Execute(Folding.ByEdge(Doc, piece, At(100, 0), At(160, 60), new Vec2(155, 5)));
        var v = View(piece);
        Near(new Vec2(100, 60), v.Points[PointAt(piece, 160, 0)]);
        Assert.Single(v.Points);
        var fold = Assert.Single(v.FoldLines);
        Assert.Equal(60 * Math.Sqrt(2), fold.A.DistanceTo(fold.B), 0.02);
        Stack.Undo();
        // Tocando el otro lado, es el resto de la pieza lo que se pliega.
        Stack.Execute(Folding.ByEdge(Doc, piece, At(100, 0), At(160, 60), new Vec2(20, 50)));
        Assert.Equal(3, View(piece).Points.Count);
        Stack.Undo();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Folding.ByEdge(Doc, piece, At(100, 0), At(20, 0), new Vec2(20, 50))));
    }

    /// <summary>Solo se pliega lo que cuelga del doblez: el otro brazo de una U no se mueve aunque la recta alargada pase por él.</summary>
    [Fact]
    public void En_una_pieza_en_u_solo_se_pliega_ese_brazo()
    {
        Vec2[] p = [new(0, 0), new(300, 0), new(300, 200), new(200, 200), new(200, 100), new(100, 100), new(100, 200), new(0, 200)];
        var draw = AddGeometryCommand.WithCorners(p, [.. p.Select((_, i) => (LineKind.Straight, new[] { VertexRef.New(i), VertexRef.New((i + 1) % p.Length) }, Array.Empty<int>()))], "U");
        Stack.Execute(draw);
        var made = new CreatePieceCommand(draw.CreatedLineIds, "U", 10);
        Stack.Execute(made);
        Stack.Execute(Folding.ByEdge(Doc, made.CreatedId, At(0, 150), At(100, 150), new Vec2(50, 190)));
        var v = View(made.CreatedId);
        Assert.Equal(2, v.Points.Count);
        Near(new Vec2(0, 100), v.Points[PointAt(made.CreatedId, 0, 200)]);
        Assert.Equal(200, All(v, FoldedPart.Contour).Max(q => q.Y), 0.01);
        Assert.DoesNotContain(All(v, FoldedPart.Contour), q => q.X < 100.01 && q.Y > 150.01);
    }

    /// <summary>«Dart Fold»: el borde queda como con la pinza cosida, y la tela se abre por el otro lado.</summary>
    [Fact]
    public void Pinza()
    {
        var (piece, l) = Box();
        Stack.Execute(Darts.Create(Doc, piece, l[0], new Vec2(80, 0), new Vec2(80, 60), 20, 60, 0, DartPress.TowardA, true, DartAxis.Square));
        var dart = Assert.Single(Doc.PieceOf(piece).Darts);
        var shape = DartGeometry.Shape(Doc, Doc.PieceOf(piece), dart);
        Stack.Execute(Folding.Dart(Doc, piece, 0));
        var v = View(piece);
        int Mouth(int leg) => Doc.LineOf(leg).PointIds.Single(q => q != dart.ApexPointId);
        var (a, b) = (Mouth(dart.LegALineId), Mouth(dart.LegBLineId));
        Vec2 Seen(int id) => v.Points.TryGetValue(id, out var moved) ? moved : Doc.PointOf(id).Position;
        Near(Seen(a), Seen(b));
        Assert.True(v.Points.ContainsKey(a) != v.Points.ContainsKey(b), "solo gira un lado");
        // El corte va de la punta al otro borde.
        var slash = Assert.Single(v.FoldLines);
        Assert.Contains(new[] { slash.A, slash.B }, q => q.DistanceTo(shape.Apex) < 0.02);
        Assert.Equal(40, slash.A.DistanceTo(slash.B), 0.05);
        // El corte que cruza de una pata a otra no se dibuja: esa tela está doblada.
        Assert.Equal(2, v.Panels.Count);
        Assert.True(v.Lines.Where(x => x.Part == FoldedPart.Cut).Sum(x => Polyline.Length(x.Points)) < Polygon.Perimeter(Doc.PieceCutLine(Doc.PieceOf(piece))) - 15);
    }

    /// <summary>«Pleat Fold»: el segundo punto va encima del primero y la tela de en medio queda doblada por debajo.</summary>
    [Fact]
    public void Un_pliegue()
    {
        var (piece, _) = Box();
        Stack.Execute(Folding.Pleats(Doc, piece, [At(60, 0), At(100, 0)]));
        var v = View(piece);
        Assert.Equal(3, v.Panels.Count);
        Near(new Vec2(120, 0), v.Points[PointAt(piece, 160, 0)]);
        Assert.Equal(120, All(v, FoldedPart.Contour).Max(p => p.X), 0.01);
        Assert.Equal([60.0, 80], v.FoldLines.Select(f => Math.Round(f.A.X, 2)).Order());
        // La tela de en medio, de 60 a 80, vuelve hacia atrás hasta 40.
        Assert.Contains(v.Lines, x => x.Part == FoldedPart.Contour && Math.Abs(x.Points.Min(p => p.X) - 40) < 0.01 && Math.Abs(x.Points.Max(p => p.X) - 60) < 0.01);
    }

    [Theory]
    [InlineData(100, 120)]
    [InlineData(120, 100)]
    public void Dos_pliegues(double first, double second)
    {
        var (piece, _) = Box();
        Stack.Execute(Folding.Pleats(Doc, piece, [At(30, 0), At(50, 0), At(first, 0), At(second, 0)]));
        var v = View(piece);
        Assert.Equal(5, v.Panels.Count);
        Assert.Equal(4, v.FoldLines.Count);
        Near(new Vec2(120, 100), v.Points[PointAt(piece, 160, 100)]);
        Assert.DoesNotContain(PointAt(piece, 0, 0), v.Points.Keys);
    }

    [Fact]
    public void Dos_pliegues_que_se_montan_avisan()
    {
        var (piece, _) = Box();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Folding.Pleats(Doc, piece, [At(30, 0), At(80, 0), At(50, 0), At(120, 0)])));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Folding.Pleats(Doc, piece, [At(30, 0)])));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Folding.Pleats(Doc, piece, [At(30, 0), At(30, 0)])));
        Assert.Null(Doc.FoldOf(piece));
    }

    /// <summary>«Unfold» quita el doblez sin dejar nada; «Unfold Keep» deja su línea dentro de la pieza.</summary>
    [Fact]
    public void Desplegar_sin_y_con_linea()
    {
        var (piece, _) = Box();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Folding.Unfold(Doc, piece, false)));
        Stack.Execute(Folding.MatchPoints(Doc, piece, At(0, 0), At(120, 0)));
        Stack.Execute(Folding.Unfold(Doc, piece, false));
        Assert.Null(Doc.FoldOf(piece));
        Assert.Empty(Doc.PieceOf(piece).Internals);
        Stack.Undo();
        Assert.NotNull(Doc.FoldOf(piece));
        Stack.Execute(Folding.Unfold(Doc, piece, true));
        Assert.Null(Doc.FoldOf(piece));
        var line = Doc.LineVertices(Doc.LineOf(Assert.Single(Doc.PieceOf(piece).Internals).LineId));
        Assert.All(line, p => Assert.Equal(60, p.X, 0.01));
        Assert.Equal(100, line[0].DistanceTo(line[^1]), 0.01);
        Assert.Equal(16000, Area(piece), 6);
        // La línea que ya estaba entera no se repite.
        var own = Doc.PieceOf(piece).Internals[0].LineId;
        Stack.Execute(Folding.ByLine(Doc, piece, own, new Vec2(10, 50)));
        Stack.Execute(Folding.Unfold(Doc, piece, true));
        Assert.Single(Doc.PieceOf(piece).Internals);
    }

    [Fact]
    public void Desplegar_un_pliegue_deja_sus_dos_lineas()
    {
        var (piece, _) = Box();
        Stack.Execute(Folding.Pleats(Doc, piece, [At(60, 0), At(100, 0)]));
        Stack.Execute(Folding.Unfold(Doc, piece, true));
        Assert.Equal(2, Doc.PieceOf(piece).Internals.Count);
    }

    /// <summary>El doblez va con la pieza al moverla, girarla o voltearla.</summary>
    [Fact]
    public void El_doblez_va_con_la_pieza()
    {
        var (piece, _) = Box();
        Stack.Execute(PieceMoves.Move(Doc, piece, new Vec2(30, 10)));
        Stack.Execute(Folding.ByEdge(Doc, piece, At(130, 10), At(190, 70), new Vec2(185, 15)));
        Near(new Vec2(130, 70), Assert.Single(View(piece).Points).Value);
        Stack.Execute(PieceMoves.Rotate(Doc, piece, 90, new Vec2(0, 0)));
        Near(new Vec2(-70, 130), Assert.Single(View(piece).Points).Value);
        Stack.Execute(PieceMoves.Flip(Doc, piece, true, false));
        var v = View(piece);
        var id = Assert.Single(v.Points).Key;
        // La punta sigue siendo la misma y cae a la misma distancia de donde estaba.
        Assert.Equal(60 * Math.Sqrt(2), v.Points[id].DistanceTo(Doc.PointOf(id).Position), 0.02);
        Assert.Equal(60 * Math.Sqrt(2), Assert.Single(v.FoldLines).A.DistanceTo(v.FoldLines[0].B), 0.02);
    }

    /// <summary>Si se cambia la pieza plegada, se ve plegada con el cambio.</summary>
    [Fact]
    public void Cambiar_la_pieza_plegada()
    {
        var (piece, _) = Box();
        var (stay, move) = (PointAt(piece, 0, 0), PointAt(piece, 160, 0));
        Stack.Execute(Folding.MatchPoints(Doc, piece, new(new Vec2(0, 0), stay), new(new Vec2(160, 0), move)));
        Stack.Execute(PointEdits.MovePoints(Doc, [move, PointAt(piece, 160, 100)], new Vec2(40, 0)));
        var v = View(piece);
        Assert.Equal(100, Assert.Single(v.FoldLines).A.X, 0.01);
        Near(new Vec2(0, 0), v.Points[move]);
    }

    /// <summary>En las demás tallas se pliega por el mismo sitio de la pieza, que se mueve con ella.</summary>
    [Fact]
    public void Se_pliega_en_todas_las_tallas()
    {
        var (piece, _) = Box();
        var (stay, move) = (PointAt(piece, 0, 0), PointAt(piece, 160, 0));
        foreach (var id in new[] { move, PointAt(piece, 160, 100) })
            Stack.Execute(new SetGradeCommand(id, [.. Enumerable.Repeat(new Vec2(10, 0), Doc.Sizes.StepCount)]));
        Stack.Execute(Folding.MatchPoints(Doc, piece, new(new Vec2(0, 0), stay), new(new Vec2(160, 0), move)));
        for (var k = 0; k < Doc.Sizes.Count; k++) Near(new Vec2(0, 0), View(piece, Doc.ForSize(k)).Points[move]);
        Stack.Execute(Folding.Unfold(Doc, piece, true));
        var line = Assert.Single(Doc.PieceOf(piece).Internals).LineId;
        var big = Doc.ForSize(Doc.Sizes.BaseIndex + 1);
        Assert.All(big.LineVertices(big.LineOf(line)), p => Assert.Equal(85, p.X, 0.01));
    }

    [Fact]
    public void Lo_de_dentro_se_ve_plegado()
    {
        var (piece, l) = Box();
        Stack.Execute(new AddDrillCommand(piece, new Vec2(150, 40), 3));
        Stack.Execute(new AddNotchCommand(piece, l[1], 30));
        Stack.Execute(Folding.MatchPoints(Doc, piece, At(0, 0), At(160, 0)));
        var v = View(piece);
        Near(new Vec2(10, 40), Assert.Single(v.Drills).Position);
        Assert.NotEmpty(All(v, FoldedPart.Notch));
        Assert.All(All(v, FoldedPart.Notch), p => Assert.True(p.X < 20));
        Assert.NotEmpty(All(v, FoldedPart.Grain));
    }

    [Fact]
    public void Se_guarda_y_se_abre_plegada()
    {
        var (piece, _) = Box();
        Stack.Execute(PieceMoves.Rotate(Doc, piece, 30, new Vec2(0, 0)));
        Stack.Execute(Folding.LineToLine(Doc, piece, Doc.PieceOf(piece).Edges[3].LineId, Doc.PieceOf(piece).Edges[1].LineId, Doc.PointOf(Doc.LineOf(Doc.PieceOf(piece).Edges[1].LineId).StartPointId).Position));
        var text = GbcSerializer.Serialize(Doc);
        var opened = GbcSerializer.Deserialize(text);
        Assert.Equal(Doc.FoldOf(piece), opened.FoldOf(piece));
        Assert.Equal(text, GbcSerializer.Serialize(opened));
        Assert.Equal(View(piece).Points.OrderBy(p => p.Key), View(piece, opened).Points.OrderBy(p => p.Key));
        Assert.True(GbcSerializer.FormatVersion >= 21);
        // Con datos rotos, avisa en vez de abrir algo raro.
        Assert.ThrowsAny<Exception>(() => GbcSerializer.Deserialize(text.Replace("\"LineToLine\"", "\"Otro\"")));
    }

    /// <summary>Al borrar la pieza se va su doblez, y al copiarla la copia sale desplegada.</summary>
    [Fact]
    public void Borrar_y_copiar()
    {
        var (piece, _) = Box();
        Stack.Execute(Folding.MatchPoints(Doc, piece, At(0, 0), At(160, 0)));
        Stack.Execute(PieceClipboard.Paste(Doc, PieceClipboard.Copy(Doc, [piece]), new Vec2(300, 0)));
        Assert.Null(Doc.FoldOf(Doc.Pieces[^1].Id));
        Stack.Execute(new DeletePieceCommand(piece));
        Assert.Null(Doc.FoldOf(piece));
        Stack.Undo();
        Assert.NotNull(FoldedView.Of(Doc, Doc.PieceOf(piece)));
    }

    /// <summary>Si después de plegarla la pieza cambia tanto que ya no se puede, se ve sin plegar y se puede desplegar.</summary>
    [Fact]
    public void Sin_pinza_ya_no_se_ve_plegada()
    {
        var (piece, l) = Box();
        Stack.Execute(Darts.Create(Doc, piece, l[0], new Vec2(80, 0), new Vec2(80, 60), 20, 60, 0, DartPress.TowardA, true, DartAxis.Square));
        Stack.Execute(Folding.Dart(Doc, piece, 0));
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithDarts([]));
            return b;
        }));
        Assert.NotNull(Doc.FoldOf(piece));
        Assert.Null(FoldedView.Of(Doc, Doc.PieceOf(piece)));
        Stack.Execute(Folding.Unfold(Doc, piece, true));
        Assert.Null(Doc.FoldOf(piece));
    }

    /// <summary>Lo que se corta, se imprime o se marca es siempre la pieza entera: plegarla no la cambia.</summary>
    [Fact]
    public void Plegada_se_corta_entera()
    {
        var (piece, _) = Box();
        var cut = Doc.PieceCutLine(Doc.PieceOf(piece)).ToArray();
        Stack.Execute(Folding.MatchPoints(Doc, piece, At(0, 0), At(160, 0)));
        Assert.Equal(cut, Doc.PieceCutLine(Doc.PieceOf(piece)));
        Assert.Equal(cut, Doc.ForSize(Doc.Sizes.BaseIndex).PieceCutLine(Doc.PieceOf(piece)));
    }
}

using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

/// <summary>
/// 0.37.2: al cambiar algo solo se vuelve a calcular lo que ha cambiado (antes, el proyecto entero en cada clic), y lo que se aprovecha es
/// siempre igual que recalcularlo todo.
/// </summary>
public class GeometryReuseTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly List<(int Piece, int[] Lines, int[] Points)> pieces = [];

    public GeometryReuseTests()
    {
        stack = new UndoStack(doc);
        for (var n = 0; n < 3; n++)
        {
            var by = new Vec2(n * 330, 0);
            Vec2[] p = [new(0, 0), new(120, 4), new(240, 15), new(260, 180), new(200, 245), new(190, 400), new(70, 430), new(45, 372), new(0, 350)];
            int[][] lines = [[0, 1, 2], [2, 3], [3, 4, 5], [5, 6], [6, 7, 8], [8, 0]];
            var draw = AddGeometryCommand.WithCorners([.. p.Select(q => q + by)],
                [.. lines.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, l.Select(VertexRef.New).ToArray(), Array.Empty<int>()))], "Pieza");
            stack.Execute(draw);
            var create = new CreatePieceCommand(draw.CreatedLineIds, $"Pieza {n + 1}", 10);
            stack.Execute(create);
            stack.Execute(new AddNotchCommand(create.CreatedId, draw.CreatedLineIds[2], 70));
            stack.Execute(new SetGradeCommand(draw.CreatedPointIds[3], [.. Enumerable.Repeat(new Vec2(5, 2), doc.Sizes.StepCount)]));
            pieces.Add((create.CreatedId, [.. draw.CreatedLineIds], [.. draw.CreatedPointIds]));
        }
    }

    [Fact]
    public void Mover_un_punto_solo_recalcula_su_pieza()
    {
        var other = doc.PieceOf(pieces[1].Piece);
        var line = doc.LinePolyline(doc.LineOf(pieces[1].Lines[0]));
        var (sew, cut) = (doc.PieceSewLine(other), doc.PieceCutLine(other));
        var sized = doc.ForSize(0).PieceCutLine(doc.ForSize(0).PieceOf(other.Id));
        var mine = doc.PieceCutLine(doc.PieceOf(pieces[0].Piece));

        stack.Execute(new MovePointCommand(pieces[0].Points[4], new Vec2(5, 5)));

        Assert.Same(line, doc.LinePolyline(doc.LineOf(pieces[1].Lines[0])));
        Assert.Same(sew, doc.PieceSewLine(other));
        Assert.Same(cut, doc.PieceCutLine(other));
        Assert.Same(sized, doc.ForSize(0).PieceCutLine(doc.ForSize(0).PieceOf(other.Id)));
        Assert.NotSame(mine, doc.PieceCutLine(doc.PieceOf(pieces[0].Piece)));
    }

    [Fact]
    public void La_copia_de_la_vista_previa_aprovecha_lo_calculado()
    {
        var piece = doc.PieceOf(pieces[2].Piece);
        var cut = doc.PieceCutLine(piece);
        var copy = doc.CloneForPreview();
        Assert.Same(cut, copy.PieceCutLine(copy.PieceOf(piece.Id)));
        // Lo que se cambia en la copia no toca al original.
        new MovePointCommand(pieces[2].Points[3], new Vec2(-20, 10)).Do(copy);
        Assert.NotSame(cut, copy.PieceCutLine(copy.PieceOf(piece.Id)));
        Assert.Same(cut, doc.PieceCutLine(piece));
    }

    /// <summary>Muchos cambios al azar, con deshacer y rehacer: todo tiene que salir igual que en un documento recién abierto.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Lo_aprovechado_es_igual_que_lo_recalculado(int seed)
    {
        var random = new Random(seed);
        // La esquina de una pieza sigue a la de otra: si cambia la otra, cambia esta.
        stack.Execute(SeamEdits.Match(doc, pieces[0].Piece, pieces[0].Points[2], pieces[0].Lines[1], pieces[1].Piece, pieces[1].Points[2], pieces[1].Lines[1],
            squared: false, CornerNotch.None, 1));
        Same("casar esquinas");
        var did = 0;
        for (var i = 0; i < 60; i++)
        {
            var (id, lines, points) = pieces[random.Next(3)];
            if (doc.FindPiece(id) is not { } piece) continue;
            Vec2 Jitter(double by) => new(random.NextDouble() * by - by / 2, random.NextDouble() * by - by / 2);
            var what = random.Next(9);
            try
            {
                switch (what)
                {
                    case 0:
                        var point = points[random.Next(points.Length)];
                        if (doc.FindPoint(point) is not null) stack.Execute(new MovePointCommand(point, Jitter(12)));
                        break;
                    case 1: stack.Execute(PieceMoves.Move(doc, id, Jitter(40))); break;
                    case 2: stack.Execute(PieceMoves.Rotate(doc, id, random.Next(-40, 40), PieceMoves.Center(doc, id))); break;
                    case 3: stack.Execute(new SetSeamCommand(id, random.Next(piece.Edges.Count), random.Next(5, 25))); break;
                    case 4:
                        var waist = doc.LinePolyline(doc.LineOf(lines[0]));
                        var middle = Polyline.AtDistance(waist, Polyline.Length(waist) / 2).Point;
                        stack.Execute(Darts.Create(doc, id, lines[0], middle, middle + (PieceMoves.Center(doc, id) - middle) * 0.5, 15, null, 0, DartPress.TowardA, true));
                        break;
                    case 5: if (piece.Darts.Count > 0) stack.Execute(Darts.Adjust(doc, id, 0, random.Next(8, 25), null)); break;
                    case 6: stack.Undo(); break;
                    case 7: stack.Redo(); break;
                    default:
                        var graded = points[random.Next(points.Length)];
                        if (doc.FindPoint(graded) is not null) stack.Execute(new SetGradeCommand(graded, [.. Enumerable.Repeat(Jitter(10), doc.Sizes.StepCount)]));
                        break;
                }
                did++;
            }
            catch (ArgumentException)
            {
                // Hay cambios que no se pueden hacer: lo que importa es que el dibujo siga siendo el bueno.
            }
            Same($"cambio {i} ({what})");
        }
        Assert.True(did > 30, $"solo se hicieron {did} cambios");
    }

    private void Same(string when)
    {
        var fresh = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Compare(doc, fresh, when);
        for (var k = 0; k < doc.Sizes.Count; k++) Compare(doc.ForSize(k), fresh.ForSize(k), $"{when}, talla {k}");
        var copy = doc.CloneForPreview();
        Compare(copy, fresh, when + ", copia");
    }

    private static void Compare(PatternDocument a, PatternDocument b, string when)
    {
        foreach (var l in a.Lines) Assert.True(a.LinePolyline(l).SequenceEqual(b.LinePolyline(b.LineOf(l.Id))), $"{when}: línea {l.Id}");
        foreach (var p in a.Pieces)
        {
            var q = b.PieceOf(p.Id);
            Assert.True(a.PieceSewLine(p).SequenceEqual(b.PieceSewLine(q)), $"{when}: costura de {p.Name}");
            Assert.True(Cut(a, p).SequenceEqual(Cut(b, q)), $"{when}: corte de {p.Name}");
        }
    }

    private static IReadOnlyList<Vec2> Cut(PatternDocument d, PieceEntity p)
    {
        try
        {
            return d.PieceCutLine(p);
        }
        catch (ArgumentException)
        {
            return [];
        }
    }
}

using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: trasladar una pinza girando el borde alrededor del ápice.</summary>
public class DartTransferTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;
    private readonly int right;
    private readonly double angle;

    /// <summary>Cuerpo 200 × 300 con una pinza en el hombro (borde de arriba): boca 20 en x = 100, ápice (100, 200).</summary>
    public DartTransferTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 200, 300);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        piece = create.CreatedId;
        var top = doc.Lines.Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y - 300) < 1e-9)).Id;
        right = doc.Lines.Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.X - 200) < 1e-9)).Id;
        stack.Execute(Darts.Create(doc, piece, top, new Vec2(100, 300), new Vec2(100, 200), 20, null, 0, DartPress.TowardA, marks: true));
        var p = doc.PieceOf(piece);
        angle = DartGeometry.Shape(doc, p, p.Darts[0]).AngleRad;
    }

    private PieceEntity Piece => doc.PieceOf(piece);

    private double Border(PieceEntity p)
    {
        var legs = p.Darts.SelectMany(d => new[] { d.LegALineId, d.LegBLineId }).ToHashSet();
        return p.Edges.Where(e => !legs.Contains(e.LineId)).Sum(e => doc.LineLength(doc.LineOf(e.LineId)));
    }

    [Fact]
    public void Trasladar_entera_cierra_la_vieja_y_abre_la_nueva()
    {
        var old = Piece.Darts[0];
        var border = Border(Piece);
        stack.Execute(Darts.Transfer(doc, piece, 0, right, new Vec2(200, 150), 100));

        var p = Piece;
        var dart = Assert.Single(p.Darts);
        Assert.Null(DartGeometry.Problem(doc, p, dart));
        var s = DartGeometry.Shape(doc, p, dart);
        Assert.True(s.Apex.NearlyEquals(new Vec2(100, 200)));
        Assert.Equal(angle, s.AngleRad, 9);
        Assert.Null(doc.FindLine(old.LegALineId));
        Assert.Null(doc.FindLine(old.LegBLineId));
        Assert.Contains(new[] { s.MouthA, s.MouthB }, m => m.NearlyEquals(new Vec2(200, 150), 1e-6));
        // La boca vieja queda en un solo punto del borde, y el borde mide lo mismo.
        Assert.Single(doc.Points, q => q.Position.NearlyEquals(new Vec2(90, 300), 1e-6));
        Assert.DoesNotContain(doc.Points, q => q.Position.NearlyEquals(new Vec2(110, 300), 1e-6));
        Assert.Equal(border, Border(p), 6);
        Assert.Equal(2, p.Notches.Count);
    }

    [Fact]
    public void Trasladar_la_mitad_deja_dos_pinzas()
    {
        stack.Execute(Darts.Transfer(doc, piece, 0, right, new Vec2(200, 150), 50));
        var p = Piece;
        Assert.Equal(2, p.Darts.Count);
        foreach (var d in p.Darts)
        {
            Assert.Null(DartGeometry.Problem(doc, p, d));
            Assert.Equal(angle / 2, DartGeometry.Shape(doc, p, d).AngleRad, 9);
        }
    }

    [Fact]
    public void Los_puntos_girados_giran_su_regla()
    {
        var corner = doc.Points.Single(q => q.Position.NearlyEquals(new Vec2(200, 300))).Id;
        stack.Execute(new SetGradeCommand(corner, [new(10, 0), new(10, 0), new(10, 0), new(10, 0)]));
        stack.Execute(Darts.Transfer(doc, piece, 0, right, new Vec2(200, 150), 100));
        var g = doc.FindPoint(corner)!.Grade![0];
        Assert.Equal(10, g.Length, 9);
        Assert.Equal(angle, Math.Abs(Math.Atan2(g.Y, g.X)), 9);
    }

    [Fact]
    public void Deshacer_lo_devuelve_todo()
    {
        var before = (doc.Points.Select(q => (q.Id, q.Position)).ToArray(), doc.Lines.ToArray(), Piece);
        stack.Execute(Darts.Transfer(doc, piece, 0, right, new Vec2(200, 150), 100));
        stack.Undo();
        Assert.Equal(before.Item1, doc.Points.Select(q => (q.Id, q.Position)).ToArray());
        Assert.Equal(before.Item2, doc.Lines.ToArray());
        Assert.Equal(before.Item3, Piece);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(150)]
    [InlineData(double.NaN)]
    public void Porcentaje_no_valido(double percent)
    {
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Darts.Transfer(doc, piece, 0, right, new Vec2(200, 150), percent)));
        Assert.Contains("El porcentaje debe estar entre 0 y 100", e.Message);
    }

    [Fact]
    public void Sobre_una_pata_o_junto_a_la_boca_no_vale()
    {
        var dart = Piece.Darts[0];
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Darts.Transfer(doc, piece, 0, dart.LegALineId, new Vec2(100, 250), 100)));
        Assert.Contains("Elige otro sitio del borde, fuera de la pinza", e.Message);
        var s = DartGeometry.Shape(doc, Piece, dart);
        var border = Piece.Edges.Select(x => x.LineId).First(id => id != dart.LegALineId && id != dart.LegBLineId
            && doc.LineOf(id).PointIds.Any(q => doc.PointOf(q).Position.NearlyEquals(s.MouthB)));
        var near = s.MouthB + (doc.LinePolyline(doc.LineOf(border)).MaxBy(q => q.DistanceTo(s.MouthB)) - s.MouthB) * (0.5 / 90);
        e = Assert.Throws<ArgumentException>(() => stack.Execute(Darts.Transfer(doc, piece, 0, border, near, 100)));
        Assert.Contains("Elige otro sitio del borde, fuera de la pinza", e.Message);
    }
}

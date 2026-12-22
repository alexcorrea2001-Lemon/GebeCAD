using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: crear una pinza con clic en el borde y clic en el ápice.</summary>
public class DartCreateTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public DartCreateTests() => stack = new UndoStack(doc);

    /// <summary>Rectángulo 200 × 100 hecho pieza; devuelve la pieza y la línea del borde de arriba (y = 100).</summary>
    private (int Piece, int Top) Rect()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 200, 100);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        var top = doc.Lines.Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y - 100) < 1e-9)).Id;
        return (create.CreatedId, top);
    }

    private ICommand Make(int piece, int line, Vec2 mouth, Vec2 apex, double mouthMm, double? lengthMm = null, double backoffMm = 0, bool marks = false) =>
        Darts.Create(doc, piece, line, mouth, apex, mouthMm, lengthMm, backoffMm, DartPress.TowardA, marks);

    [Fact]
    public void Crea_la_pinza_con_su_marca()
    {
        var (piece, top) = Rect();
        stack.Execute(Make(piece, top, new Vec2(100, 100), new Vec2(100, 20), 20));
        var p = doc.PieceOf(piece);
        Assert.Equal(7, p.Edges.Count); // arriba: dos trozos de borde y las dos patas
        var dart = Assert.Single(p.Darts);
        Assert.Null(DartGeometry.Problem(doc, p, dart));
        var s = DartGeometry.Shape(doc, p, dart);
        Assert.Equal(20, s.MouthMm, 6);
        Assert.Equal(80, s.LengthMm, 6);
        Assert.True(s.Apex.NearlyEquals(new Vec2(100, 20)), s.Apex.ToString());
        Assert.Null(doc.FindPoint(dart.ApexPointId)!.Grade);
    }

    [Fact]
    public void Largo_escrito_y_retroceso()
    {
        var (piece, top) = Rect();
        stack.Execute(Make(piece, top, new Vec2(100, 100), new Vec2(100, 60), 20, lengthMm: 80, backoffMm: 25));
        var p = doc.PieceOf(piece);
        Assert.Equal(55, DartGeometry.Shape(doc, p, p.Darts[0]).LengthMm, 6);
    }

    [Fact]
    public void Marcas_de_pinza()
    {
        var (piece, top) = Rect();
        stack.Execute(Make(piece, top, new Vec2(100, 100), new Vec2(100, 20), 20, marks: true));
        var p = doc.PieceOf(piece);
        Assert.Equal(2, p.Notches.Count);
        var notchPoints = p.Notches.Select(n => Polyline.AtDistance(doc.LinePolyline(doc.LineOf(n.LineId)), n.AlongMm).Point).ToArray();
        Assert.Contains(notchPoints, q => q.NearlyEquals(new Vec2(90, 100), 1e-6));
        Assert.Contains(notchPoints, q => q.NearlyEquals(new Vec2(110, 100), 1e-6));
        var drill = Assert.Single(p.Drills);
        Assert.True(drill.Position.NearlyEquals(new Vec2(100, 20), 1e-6), drill.Position.ToString()); // p. 76: taladro en el vértice
    }

    [Fact]
    public void Deshacer_deja_todo_como_estaba()
    {
        var (piece, top) = Rect();
        var before = (doc.Points.Count, doc.Lines.ToArray(), doc.PieceOf(piece));
        stack.Execute(Make(piece, top, new Vec2(100, 100), new Vec2(100, 20), 20, marks: true));
        stack.Undo();
        Assert.Equal(before.Item1, doc.Points.Count);
        Assert.Equal(before.Item2, doc.Lines.ToArray());
        Assert.Equal(before.Item3, doc.PieceOf(piece));
    }

    [Fact]
    public void Pinza_en_un_borde_curvo()
    {
        var add = new AddGeometryCommand([new(0, 0), new(200, 0), new(200, 100), new(100, 120), new(0, 100)],
        [
            (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
            (LineKind.Straight, [VertexRef.New(1), VertexRef.New(2)]),
            (LineKind.Curve, [VertexRef.New(2), VertexRef.New(3), VertexRef.New(4)]),
            (LineKind.Straight, [VertexRef.New(4), VertexRef.New(0)]),
        ], "x");
        stack.Execute(add);
        var create = new CreatePieceCommand(add.CreatedLineIds);
        stack.Execute(create);
        var curve = add.CreatedLineIds[2];
        var poly = doc.LinePolyline(doc.LineOf(curve));
        var center = Polyline.Closest(poly, new Vec2(100, 120)).Along;

        stack.Execute(Make(create.CreatedId, curve, new Vec2(100, 120), new Vec2(100, 40), 20));
        var p = doc.PieceOf(create.CreatedId);
        var s = DartGeometry.Shape(doc, p, p.Darts[0]);
        var alongs = new[] { s.MouthA, s.MouthB }.Select(m => Polyline.Closest(poly, m).Along).OrderBy(a => a).ToArray();
        // 0.27: la curva cortada sigue a la original a menos de medio milímetro.
        Assert.InRange(alongs[0], center - 10 - LineParts.CutToleranceMm, center - 10 + LineParts.CutToleranceMm);
        Assert.InRange(alongs[1], center + 10 - LineParts.CutToleranceMm, center + 10 + LineParts.CutToleranceMm);
        Assert.Null(DartGeometry.Problem(doc, p, p.Darts[0]));
    }

    [Theory]
    [InlineData(0, null, 0, "Escribe el ancho de la pinza")]
    [InlineData(double.NaN, null, 0, "Escribe el ancho de la pinza")]
    [InlineData(300, null, 0, "El ancho no cabe en esa línea")]
    [InlineData(20, 5.0, 0, "La pinza es demasiado corta")]
    [InlineData(20, 30.0, 25, "La pinza es demasiado corta")]
    [InlineData(20, null, -5, "El retroceso no puede ser negativo")]
    public void Errores(double mouth, double? length, double backoff, string message)
    {
        var (piece, top) = Rect();
        var before = doc.PieceOf(piece);
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Make(piece, top, new Vec2(100, 100), new Vec2(100, 20), mouth, length, backoff)));
        Assert.Contains(message, e.Message);
        Assert.Equal(before, doc.PieceOf(piece));
    }

    [Fact]
    public void Apice_fuera_de_la_pieza_no_vale()
    {
        var (piece, top) = Rect();
        var before = doc.Lines.Count;
        Assert.Throws<ArgumentException>(() => stack.Execute(Make(piece, top, new Vec2(100, 100), new Vec2(100, 150), 20)));
        Assert.Equal(before, doc.Lines.Count);
    }

    [Fact]
    public void Borde_compartido_con_otra_pieza_no_vale()
    {
        var (piece, top) = Rect();
        var line = doc.LineOf(top);
        var other = new AddGeometryCommand([new(200, 200), new(0, 200)],
        [
            (LineKind.Straight, [VertexRef.Existing(doc.Points.Single(q => q.Position.NearlyEquals(new Vec2(200, 100))).Id), VertexRef.New(0)]),
            (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
            (LineKind.Straight, [VertexRef.New(1), VertexRef.Existing(doc.Points.Single(q => q.Position.NearlyEquals(new Vec2(0, 100))).Id)]),
        ], "x");
        stack.Execute(other);
        stack.Execute(new CreatePieceCommand([line.Id, .. other.CreatedLineIds]));
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Make(piece, top, new Vec2(100, 100), new Vec2(100, 20), 20)));
        Assert.Contains("Ese borde es de dos piezas", e.Message);
    }

    [Fact]
    public void Sobre_la_pata_de_otra_pinza_no_vale()
    {
        var (piece, top) = Rect();
        stack.Execute(Make(piece, top, new Vec2(100, 100), new Vec2(100, 20), 20));
        var dart = doc.PieceOf(piece).Darts[0];
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Make(piece, dart.LegALineId, new Vec2(95, 60), new Vec2(60, 50), 10)));
        Assert.Contains("Haz clic en el borde, fuera de las pinzas", e.Message);
        Assert.Equal(dart, Assert.Single(doc.PieceOf(piece).Darts));
    }
}

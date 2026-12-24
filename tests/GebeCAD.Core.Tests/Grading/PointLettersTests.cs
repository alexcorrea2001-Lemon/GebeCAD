using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using GebeCAD.Core.Tests.Construction;
using GebeCAD.Core.Verification;
using GebeCAD.Core.View;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.54: las letras de los puntos hacen lo que dicen.</summary>
public class PointLettersTests : LinesFixture
{
    private readonly int piece;
    private readonly int[] p; // (0,0) (40,0) (160,0) (160,100) (90,100) (0,100)
    private int Next => Doc.Sizes.BaseIndex + 1;

    public PointLettersTests()
    {
        Vec2[] at = [new(0, 0), new(40, 0), new(160, 0), new(160, 100), new(90, 100), new(0, 100)];
        var draw = AddGeometryCommand.WithCorners(at,
            [(LineKind.Curve, [VertexRef.New(0), VertexRef.New(1), VertexRef.New(2)], [1]), (LineKind.Straight, [VertexRef.New(2), VertexRef.New(3)], []),
             (LineKind.Curve, [VertexRef.New(3), VertexRef.New(4), VertexRef.New(5)], [1]), (LineKind.Straight, [VertexRef.New(5), VertexRef.New(0)], [])], "x");
        Stack.Execute(draw);
        p = [.. draw.CreatedPointIds];
        var made = new CreatePieceCommand(draw.CreatedLineIds, "Pieza", 0);
        Stack.Execute(made);
        piece = made.CreatedId;
    }

    private void Grow(int i, double x, double y) => Stack.Execute(new SetGradeCommand(p[i], [.. Enumerable.Repeat(new Vec2(x, y), Doc.Sizes.StepCount)]));

    private TrackPoint On(int i) => Tracking.Points(Doc, piece, PointFilter.All).First(t => t.PointId == p[i]);

    private void Letter(int i, string letters) => Stack.Execute(InfoEdits.Point(Doc, On(i), InfoEdits.Read(Doc, On(i)) with { Attributes = letters })!);

    private Vec2 In(int i, int size) => Doc.GradedPosition(Doc.FindPoint(p[i])!, size);

    [Fact]
    public void A_escala_con_la_media_de_los_dos_de_los_lados()
    {
        Grow(5, 0, 10);
        Grow(3, 4, 20);
        Grow(4, 50, 50);
        Letter(4, "A");
        Near(new Vec2(92, 115), In(4, Next));
        Near(new Vec2(88, 85), In(4, Next - 2));
        // La talla entera lo sigue, y al quitar la letra vuelve su regla.
        Near(new Vec2(92, 115), Doc.ForSize(Next).FindPoint(p[4])!.Position);
        Stack.Undo();
        Near(new Vec2(140, 150), In(4, Next));
    }

    [Fact]
    public void P_y_X_guardan_la_distancia_al_punto_de_al_lado()
    {
        Grow(2, 10, 0);
        // En el sentido del reloj, por abajo se va de derecha a izquierda: el anterior es (160, 0).
        Letter(1, "P");
        Near(new Vec2(50, 0), In(1, Next));
        Letter(1, "X");
        Near(new Vec2(40, 0), In(1, Next));
        // Con regla propia, la letra no cuenta.
        Grow(1, 1, 1);
        Near(new Vec2(41, 1), In(1, Next));
    }

    [Fact]
    public void Con_la_linea_inclinada_en_otra_talla_el_punto_sigue_en_ella()
    {
        Grow(2, 0, 30);
        Letter(1, "X");
        var (a, b, c) = (In(0, Next), In(1, Next), In(2, Next));
        Assert.Equal(40, a.DistanceTo(b), 6);
        Assert.True(Math.Abs((b - a).Normalized().Cross((c - a).Normalized())) < 1e-9);
    }

    [Fact]
    public void Se_guardan_y_escalan_igual_al_abrir()
    {
        Grow(2, 10, 0);
        Letter(1, "P");
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Near(new Vec2(50, 0), read.GradedPosition(read.FindPoint(p[1])!, Next));
    }

    [Fact]
    public void Z_y_R_apilan_y_giran_las_tallas()
    {
        Grow(0, 5, 5);
        Grow(2, 5, 25);
        Letter(0, "Z");
        var only = SizeView.StackMap(Doc, Doc.PieceOf(piece), p[0], Next);
        Near(new Vec2(0, 0), only.Apply(In(0, Next)));
        Near(new Vec2(160, 20), only.Apply(In(2, Next)));
        Letter(2, "R");
        var turned = SizeView.StackMap(Doc, Doc.PieceOf(piece), p[0], Next);
        Near(new Vec2(0, 0), turned.Apply(In(0, Next)));
        Assert.Equal(0, turned.Apply(In(2, Next)).Y, 6);
        Assert.Equal(p[0], SizeView.StackPoint(Doc, Doc.PieceOf(piece), null));
        Assert.Equal(p[3], SizeView.StackPoint(Doc, Doc.PieceOf(piece), p[3]));
        // Solo hay una Z: al ponerla en otro punto, el de antes la pierde.
        Letter(3, "Z");
        Assert.Equal("", Doc.InfoOfPoint(p[0]).Attributes);
        Stack.Undo();
        Assert.Equal("Z", Doc.InfoOfPoint(p[0]).Attributes);
    }

    [Fact]
    public void N_y_S_cambian_la_forma()
    {
        Letter(4, "S");
        Assert.Empty(Doc.LineOf(Doc.PieceOf(piece).Edges[2].LineId).Corners);
        Letter(4, "N");
        Assert.Single(Doc.LineOf(Doc.PieceOf(piece).Edges[2].LineId).Corners);
        // Cambiar la forma a mano quita la letra que diría lo contrario.
        Stack.Execute(InfoEdits.Point(Doc, On(4), InfoEdits.Read(Doc, On(4)) with { Corner = false })!);
        Assert.Equal("", Doc.InfoOfPoint(p[4]).Attributes);
        Assert.Throws<ArgumentException>(() => InfoEdits.Point(Doc, On(4), InfoEdits.Read(Doc, On(4)) with { Attributes = "NS" }));
    }

    private Markers.Marker Placed()
    {
        Stack.Execute(new SetModelCommand(new GarmentModel("REF", "", [new Fabric("Principal", 1000)], new Dictionary<int, PieceCut> { [piece] = new("Principal", 1, false, null) }, [])));
        var quantities = new int[Doc.Sizes.Count];
        quantities[Doc.Sizes.BaseIndex] = 1;
        return Doc.Marker with { FabricWidthMm = 1000, SizeQuantities = quantities, Placements = [new Placement(new MarkerInstance(piece, Doc.Sizes.BaseIndex, 0), Vec2.Zero, false, false)] };
    }

    [Fact]
    public void Dos_F_dicen_como_va_la_pieza_en_la_marcada()
    {
        Letter(2, "F");
        var m = Placed();
        double Width(Markers.Marker x) => MarkerGeometry.PlacedShape(Doc, x, x.Placements[0]).Max(v => v.X);
        Assert.Equal(160, Width(m), 6);
        Letter(3, "F");
        Assert.Equal(100, Width(m), 6); // el lado derecho, a lo largo de la tela
        Assert.Throws<ArgumentException>(() => InfoEdits.Point(Doc, On(0), InfoEdits.Read(Doc, On(0)) with { Attributes = "F" }));
    }

    [Fact]
    public void De_la_B_a_la_Q_va_el_hueco_de_la_marcada()
    {
        var m = Placed();
        m = m with { Limits = new Dictionary<int, PieceLimits> { [piece] = new PieceLimits { Sides = new SideGaps(20, 20, 20, 20, false) } } };
        double Extra() => Math.Abs(Polygon.SignedArea(MarkerGeometry.SpaceOf(Doc, m, m.Placements[0])!)) - 16000;
        Assert.Equal(200 * 140 - 16000, Extra(), 3);
        // Por arriba, de izquierda a derecha en el sentido del reloj.
        Letter(5, "B");
        Letter(4, "Q");
        Assert.Equal(90 * 20, Extra(), 0);
        var space = MarkerGeometry.SpaceOf(Doc, m, m.Placements[0])!;
        Assert.Equal((0, 160, 120), (space.Min(v => v.X), space.Max(v => v.X), space.Max(v => v.Y)));
        // Sin la Q no hay tramo: el hueco vuelve a ir por todos los lados.
        Letter(4, "");
        Assert.Equal(200 * 140 - 16000, Extra(), 3);
    }
}

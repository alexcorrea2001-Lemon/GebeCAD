using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.16: marcas de pliegue y fruncido en la pieza y en el formato v9.</summary>
public class PleatGatherModelTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int pieceId;
    private readonly int internalId;

    public PleatGatherModelTests()
    {
        stack = new UndoStack(doc);
        stack.Execute(Construct.Rectangle(Vec2.Zero, 100, 200));
        var create = new CreatePieceCommand(doc.Lines.Select(l => l.Id).ToArray(), "Falda");
        stack.Execute(create);
        pieceId = create.CreatedId;
        var fold = Construct.Line((null, new Vec2(50, 0)), (null, new Vec2(50, 200)));
        stack.Execute(fold);
        internalId = fold.CreatedLineIds[0];
        var piece = doc.PieceOf(pieceId);
        stack.Execute(new ApplyEditCommand("x", _ =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(piece.WithInternals([new InternalLine(internalId, false)]));
            return b;
        }));
    }

    private PieceEntity Piece => doc.PieceOf(pieceId);

    private Pleat SomePleat => new(PleatKind.Knife, PleatReach.EdgeToEdge, 20, null, null, PleatSide.TowardFixed, [internalId]);

    private Gather SomeGather()
    {
        var corners = Piece.Edges.Select(e => doc.LineOf(e.LineId).StartPointId).ToArray();
        return new Gather(corners[0], corners[1], 250, null, []);
    }

    [Fact]
    public void Pliegue_con_lineas_internas_se_conserva()
    {
        var p = Piece.WithPleats([SomePleat]);
        Assert.Single(p.Pleats);
        Assert.Single(p.WithName("x").Pleats);
        Assert.Single(p.WithDarts([]).Pleats);
    }

    [Fact]
    public void Pliegue_con_una_linea_que_no_es_interna_se_descarta()
    {
        var edge = Piece.Edges[0].LineId;
        Assert.Empty(Piece.WithPleats([SomePleat with { LineIds = [edge] }]).Pleats);
    }

    [Fact]
    public void Fruncido_tiene_que_estar_en_el_contorno()
    {
        Assert.True(doc.GatherFits(Piece, SomeGather()));
        var stray = new AddPointCommand(new Vec2(500, 500));
        stack.Execute(stray);
        Assert.False(doc.GatherFits(Piece, SomeGather() with { EndPointId = stray.CreatedId }));
    }

    [Fact]
    public void Igualdad_compara_las_listas_por_su_contenido()
    {
        Assert.Equal(SomePleat, SomePleat with { LineIds = [internalId] });
        Assert.Equal(Piece.WithPleats([SomePleat]), Piece.WithPleats([SomePleat]));
        Assert.NotEqual(Piece, Piece.WithPleats([SomePleat]));
    }

    [Fact]
    public void Ida_y_vuelta_en_el_formato()
    {
        var pleat = SomePleat with { Kind = PleatKind.Inverted, Reach = PleatReach.Sewn, SewnMm = 100, DepthEndMm = 10, Side = PleatSide.TowardMoved };
        var gather = SomeGather() with { TargetLineId = internalId, BastingLineIds = [internalId] };
        stack.Execute(new ApplyEditCommand("x", _ =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(Piece.WithPleats([pleat]).WithGathers([gather]));
            return b;
        }));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc)).PieceOf(pieceId);
        Assert.Equal(pleat, Assert.Single(back.Pleats));
        Assert.Equal(gather, Assert.Single(back.Gathers));
    }

    [Fact]
    public void Tipo_de_pliegue_desconocido_no_vale()
    {
        stack.Execute(new ApplyEditCommand("x", _ =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(Piece.WithPleats([SomePleat]));
            return b;
        }));
        var json = GbcSerializer.Serialize(doc).Replace("\"kind\": \"knife\"", "\"kind\": \"x\"");
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(json));
    }
}

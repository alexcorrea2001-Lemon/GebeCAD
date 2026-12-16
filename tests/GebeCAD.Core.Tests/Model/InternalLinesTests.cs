using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

public class InternalLinesTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int pieceId;
    private readonly int hipId;

    public InternalLinesTests()
    {
        stack = new UndoStack(doc);
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 100, 200));
        var create = new CreatePieceCommand(doc.Lines.Select(l => l.Id).ToArray(), "Falda");
        stack.Execute(create);
        pieceId = create.CreatedId;
        var hip = Construct.Line((null, new Vec2(0, 120)), (null, new Vec2(100, 120)));
        stack.Execute(hip);
        hipId = hip.CreatedLineIds[0];
        var piece = doc.FindPiece(pieceId)!;
        stack.Execute(new ApplyEditCommand("x", _ =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(piece.WithInternals([new InternalLine(hipId, false)]));
            return b;
        }));
    }

    [Fact]
    public void Las_internas_cuentan_para_la_igualdad_y_se_conservan()
    {
        var piece = doc.FindPiece(pieceId)!;
        Assert.True(piece.UsesInternal(hipId));
        Assert.False(piece.UsesLine(hipId));
        Assert.Equal(piece.Internals, piece.WithName("Otra").Internals);
        Assert.Equal(piece.Internals, piece.WithSeams(piece.SeamMm).Internals);
        Assert.False(piece.Equals(piece.WithInternals([])));
    }

    [Fact]
    public void Formato_v7_guarda_y_lee_las_internas()
    {
        var json = GbcSerializer.Serialize(doc);
        Assert.Contains($"\"formatVersion\": {GebeCAD.Core.IO.GbcSerializer.FormatVersion}", json);
        var back = GbcSerializer.Deserialize(json);
        Assert.Equal(doc.FindPiece(pieceId), back.FindPiece(pieceId));
    }

    [Fact]
    public void Interna_que_no_existe_se_rechaza_al_leer()
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(GbcSerializer.Serialize(doc))!;
        node["pieces"]![0]!["internals"]![0]!["line"] = 9999;
        var json = node.ToJsonString();
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(json));
    }

    [Fact]
    public void Borrar_la_interna_no_borra_la_pieza()
    {
        stack.Execute(new DeleteLineCommand(hipId));
        var piece = Assert.Single(doc.Pieces);
        Assert.Empty(piece.Internals);
        stack.Undo();
        Assert.True(doc.FindPiece(pieceId)!.UsesInternal(hipId));
    }

    [Fact]
    public void Cortar_la_interna_deja_dos_internas()
    {
        stack.Execute(LineEdits.Split(doc, hipId, true, 40));
        var piece = doc.FindPiece(pieceId)!;
        Assert.Equal(2, piece.Internals.Count);
        Assert.All(piece.Internals, i => Assert.NotNull(doc.FindLine(i.LineId)));
        stack.Execute(LineEdits.Join(doc, piece.Internals.Select(i => i.LineId).ToArray()));
        Assert.Single(doc.FindPiece(pieceId)!.Internals);
    }

    [Fact]
    public void Unir_contorno_con_interna_se_rechaza()
    {
        var piece = doc.FindPiece(pieceId)!;
        var left = doc.Lines.First(l => doc.LineVertices(l).All(p => Math.Abs(p.X) < 1e-9) && piece.UsesLine(l.Id));
        // La interna empieza en (0,120), que no es extremo del costado: se corta antes el costado ahí.
        stack.Execute(LineEdits.SplitAtPoint(doc, left.Id, doc.FindLine(hipId)!.StartPointId));
        var part = doc.Lines.First(l => piece.UsesLine(l.Id) == false && doc.FindPiece(pieceId)!.UsesLine(l.Id) && l.Uses(doc.FindLine(hipId)!.StartPointId));
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.Join(doc, [part.Id, hipId])));
        Assert.Contains("interna", e.Message);
    }

    [Fact]
    public void Una_linea_no_puede_ser_contorno_e_interna()
    {
        var piece = doc.FindPiece(pieceId)!;
        var cmd = new ApplyEditCommand("x", _ =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(piece.WithInternals([new InternalLine(piece.Edges[0].LineId, false)]));
            return b;
        });
        Assert.Throws<ArgumentException>(() => stack.Execute(cmd));
    }
}

using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Tests.Construction;

namespace GebeCAD.Core.Tests.IO;

/// <summary>0.16: las pinzas en el formato .gbc v9.</summary>
public class GbcDartTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly PieceEntity piece;

    public GbcDartTests()
    {
        stack = new UndoStack(doc);
        (piece, _) = DartGeometryTests.WaistDart(doc, stack);
    }

    [Fact]
    public void Ida_y_vuelta_conserva_las_pinzas()
    {
        stack.Execute(new SetDartPressCommandForTest(piece.Id, DartPress.TowardB));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.PieceOf(piece.Id).Darts, back.PieceOf(piece.Id).Darts);
        Assert.Equal(DartPress.TowardB, back.PieceOf(piece.Id).Darts[0].Press);
        Assert.Contains("\"darts\"", GbcSerializer.Serialize(doc));
    }

    [Fact]
    public void Un_archivo_v8_sin_pinzas_sigue_abriendo()
    {
        var plain = new PatternDocument();
        new UndoStack(plain).Execute(new AddPointCommand(new Vec2(1, 2)));
        var json = GbcSerializer.Serialize(plain).Replace($"\"formatVersion\": {GbcSerializer.FormatVersion}", "\"formatVersion\": 8");
        Assert.Single(GbcSerializer.Deserialize(json).Points);
    }

    [Fact]
    public void Marca_rota_se_descarta_y_el_archivo_abre()
    {
        var free = new AddGeometryCommand([new(500, 500), new(600, 500)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)])], "x");
        stack.Execute(free);
        var legA = piece.Darts[0].LegALineId;
        var json = GbcSerializer.Serialize(doc).Replace($"\"legA\": {legA},", $"\"legA\": {free.CreatedLineIds[0]},");
        Assert.Contains($"\"legA\": {free.CreatedLineIds[0]},", json);
        var back = GbcSerializer.Deserialize(json);
        Assert.Empty(back.PieceOf(piece.Id).Darts);
        Assert.Equal(piece.Edges, back.PieceOf(piece.Id).Edges);
    }

    [Fact]
    public void Planchado_desconocido_no_vale()
    {
        var json = GbcSerializer.Serialize(doc).Replace("\"press\": \"a\"", "\"press\": \"x\"");
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(json));
    }
}

/// <summary>Cambia el planchado de la primera pinza (solo para preparar pruebas antes de la Tarea 7).</summary>
internal sealed class SetDartPressCommandForTest(int pieceId, DartPress press) : PieceEditCommand(pieceId)
{
    public override string Description => "prueba";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece) =>
        piece.WithDarts([piece.Darts[0] with { Press = press }]);
}

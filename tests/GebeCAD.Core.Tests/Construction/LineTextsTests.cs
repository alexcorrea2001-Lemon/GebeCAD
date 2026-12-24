using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;
using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.54: textos por una línea, color de cada pieza y cuándo se tocó.</summary>
public class LineTextsTests : LinesFixture
{
    private IReadOnlyList<(Vec2 At, double AngleDeg)> Letters(int piece, LineText t) => LineTexts.Place(Doc, Doc.PieceOf(piece), t, [.. t.Text.Select(_ => t.HeightMm * PlotText.LetterWidth)]);

    [Fact]
    public void En_cada_lado_del_contorno_va_por_dentro_y_se_lee_del_derecho()
    {
        var (piece, lines) = Box();
        foreach (var line in lines)
        {
            Stack.Execute(LineTexts.Add(Doc, piece, new LineText(line, "COSER", 8, 0.5)));
            var letters = Letters(piece, Doc.PieceOf(piece).Style.LineTexts[^1]);
            Assert.Equal(5, letters.Count);
            Assert.All(letters, l => Assert.True(Polygon.Contains(Doc.PieceSewLine(Doc.PieceOf(piece)), l.At), $"{line}: {l.At}"));
            // De izquierda a derecha, o de abajo arriba.
            Assert.All(letters, l => Assert.InRange(l.AngleDeg, -89.9, 90.1));
            Assert.True(letters[^1].At.X > letters[0].At.X + 1 || letters[^1].At.Y > letters[0].At.Y + 1);
        }
        Stack.Execute(LineTexts.Add(Doc, piece, new LineText(lines[0], "FUERA", 8, 0.5, OtherSide: true)));
        Assert.All(Letters(piece, Doc.PieceOf(piece).Style.LineTexts[^1]), l => Assert.True(l.At.Y < 0));
    }

    [Fact]
    public void Sigue_a_la_curva_y_a_la_linea_cuando_se_mueve()
    {
        var (piece, _) = Box();
        var curve = Line([new(20, 40), new(80, 70), new(140, 40)]);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([new InternalLine(curve, false)]));
            return b;
        }));
        Stack.Execute(LineTexts.Add(Doc, piece, new LineText(curve, "BOLSILLO", 6, 0.5)));
        var text = Assert.Single(Doc.PieceOf(piece).Style.LineTexts);
        var before = Letters(piece, text);
        Assert.True(before[0].AngleDeg > 5 && before[^1].AngleDeg < -5);
        Assert.All(before, l => Assert.Equal(6 * 0.85, Polyline.Closest(Doc.LinePolyline(Doc.LineOf(curve)), l.At).Distance, 0));
        Stack.Execute(PieceMoves.Move(Doc, piece, new Vec2(500, 0)));
        Near(before[3].At + new Vec2(500, 0), Letters(piece, text)[3].At);
    }

    [Fact]
    public void Lo_que_no_cabe_se_dice_y_se_quita_el_que_esta_mas_cerca()
    {
        var (piece, lines) = Box();
        Assert.Contains("no cabe", Assert.Throws<ArgumentException>(() => LineTexts.Add(Doc, piece, new LineText(lines[1], "Un texto demasiado largo para ese lado", 10, 0.5))).Message);
        Stack.Execute(LineTexts.Add(Doc, piece, new LineText(lines[0], "UNO", 8, 0.2)));
        Stack.Execute(LineTexts.Add(Doc, piece, new LineText(lines[0], "DOS", 8, 0.8)));
        Stack.Execute(LineTexts.Remove(Doc, piece, lines[0], 0.9));
        Assert.Equal("UNO", Assert.Single(Doc.PieceOf(piece).Style.LineTexts).Text);
        Assert.Throws<ArgumentException>(() => LineTexts.Remove(Doc, piece, lines[2], 0.5));
    }

    [Fact]
    public void Se_guarda_se_copia_con_la_pieza_y_sale_en_el_papel()
    {
        var (piece, lines) = Box();
        Stack.Execute(LineTexts.Add(Doc, piece, new LineText(lines[0], "{pieza} {talla}", 8, 0.25, true)));
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(Doc.PieceOf(piece).Style, read.PieceOf(piece).Style);
        var sheet = PiecePlotting.Build(Doc, PiecePlot.Default with { Notes = true }, new DateTime(2026, 1, 1)).Sheet;
        var written = string.Concat(sheet.Texts.Where(t => t.Text.Length == 1).Select(t => t.Text));
        Assert.Contains("Pieza", written);
        Stack.Execute(PieceEdits.Mirror(Doc, piece, Line([new(300, 0), new(300, 100)])));
        var copy = Doc.Pieces[^1];
        Assert.True(copy.UsesLine(Assert.Single(copy.Style.LineTexts).LineId));
    }

    [Fact]
    public void Color_de_la_pieza_propio_por_orden_o_por_tela()
    {
        var (a, _) = Box();
        var rect = Construct.Rectangle(new Vec2(300, 0), 50, 50);
        Stack.Execute(rect);
        var b = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(b);
        PieceEntity P(int id) => Doc.PieceOf(id);
        Assert.Null(PieceColors.FillOf(Doc, P(a), PieceFillMode.None));
        Assert.NotEqual(PieceColors.FillOf(Doc, P(a), PieceFillMode.Piece), PieceColors.FillOf(Doc, P(b.CreatedId), PieceFillMode.Piece));
        Stack.Execute(InfoEdits.Color(Doc, a, "#d9534f"));
        Assert.Equal("#D9534F", PieceColors.FillOf(Doc, P(a), PieceFillMode.Piece));
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal("#D9534F", read.InfoOfPiece(a).Color);
        Assert.Throws<ArgumentException>(() => InfoEdits.Color(Doc, a, "rojo"));
        Stack.Execute(new SetModelCommand(new GarmentModel("", "", [new Fabric("Principal", 1500), new Fabric("Forro", 1500)],
            new Dictionary<int, PieceCut> { [a] = new("Forro", 1, false, null), [b.CreatedId] = new("Forro", 1, false, null) }, [])));
        Assert.Equal(PieceColors.FillOf(Doc, P(a), PieceFillMode.Fabric), PieceColors.FillOf(Doc, P(b.CreatedId), PieceFillMode.Fabric));
    }

    [Fact]
    public void Se_apunta_cuando_se_toca_cada_pieza_y_solo_esa()
    {
        var clock = StampPieces.Now;
        try
        {
            StampPieces.Now = () => new DateTime(2026, 5, 1, 9, 30, 12);
            var (a, _) = Box();
            var rect = Construct.Rectangle(new Vec2(300, 0), 50, 50);
            Stack.Execute(rect);
            var b = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
            Stack.Execute(b);
            StampPieces.Now = () => new DateTime(2026, 5, 2, 10, 0, 0);
            Stack.Execute(new SetSeamCommand(a, null, 15));
            Assert.Equal(new DateTime(2026, 5, 2, 10, 0, 0), Doc.InfoOfPiece(a).Touched);
            Assert.Equal(new DateTime(2026, 5, 1, 9, 30, 0), Doc.InfoOfPiece(b.CreatedId).Touched);
            Stack.Undo();
            Assert.Equal(new DateTime(2026, 5, 1, 9, 30, 0), Doc.InfoOfPiece(a).Touched);
            var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
            Assert.Equal(new DateTime(2026, 5, 1, 9, 30, 0), read.InfoOfPiece(b.CreatedId).Touched);
        }
        finally
        {
            StampPieces.Now = clock;
        }
    }
}

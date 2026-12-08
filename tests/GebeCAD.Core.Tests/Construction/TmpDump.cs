using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using System.Globalization;

namespace GebeCAD.Core.Tests.Construction;

public class TmpDump
{
    [Fact]
    public void Dump()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 400, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, "P");
        stack.Execute(create);
        var piece = create.CreatedId;
        int EdgeAt(Vec2 at) => doc.PieceOf(piece).Edges.Select(e => e.LineId).First(l => Polyline.Closest(doc.LinePolyline(doc.LineOf(l)), at).Distance < 1e-6);
        void D(Vec2 m, Vec2 a, DartPress p) => stack.Execute(Darts.Create(doc, piece, EdgeAt(m), m, a, 40, null, 0, p, false));
        D(new Vec2(150, 200), new Vec2(150, 100), DartPress.TowardA);
        D(new Vec2(250, 200), new Vec2(300, 120), DartPress.TowardB);
        D(new Vec2(0, 130), new Vec2(80, 125), DartPress.TowardA);
        D(new Vec2(0, 70), new Vec2(70, 30), DartPress.TowardB);
        string S(IEnumerable<Vec2> pts) => string.Join(" ", pts.Select(p => p.X.ToString("0.##", CultureInfo.InvariantCulture) + "," + p.Y.ToString("0.##", CultureInfo.InvariantCulture)));
        var pc = doc.PieceOf(piece);
        Assert.Fail("SEW " + S(doc.PieceSewLine(pc)) + " CUT " + S(doc.PieceCutLine(pc)));
    }
}

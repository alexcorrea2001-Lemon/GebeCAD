using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.App;

/// <summary>Un vestido inventado, para las capturas del README (1.0.0): no sale de ningún patrón de verdad.</summary>
internal static class ExampleDress
{
    public const string Front = "Delantero", Back = "Espalda", Sleeve = "Manga", Facing = "Vista", Pocket = "Bolsillo";

    /// <param name="cuts">Con cuántas veces se corta cada pieza y en qué tela; sin ello, en el dibujo solo sale su nombre.</param>
    public static PatternDocument Build(bool cuts)
    {
        var doc = new PatternDocument();
        var undo = new UndoStack(doc);
        void Do(ICommand c) => undo.Execute(c);

        (int Id, IReadOnlyList<int> Lines, IReadOnlyList<int> Points) Piece(string name, Vec2 at, int way, Vec2[] p, int[][] outline, Vec2 grain, double length, double seam = 10)
        {
            Vec2 V(Vec2 q) => new(at.X + way * q.X, at.Y + q.Y);
            var draw = AddGeometryCommand.WithCorners([.. p.Select(V)],
                [.. outline.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, l.Select(VertexRef.New).ToArray(), Array.Empty<int>()))], name);
            Do(draw);
            Do(PieceEdits.CreateTrace(doc, draw.CreatedLineIds, [], null, seam, name));
            var id = doc.Pieces[^1].Id;
            Do(new SetGrainCommand(id, V(grain), V(grain + new Vec2(0, length))));
            return (id, draw.CreatedLineIds, draw.CreatedPointIds);
        }

        // Medio cuerpo: bajo, falda, costado, sisa, hombro, escote y centro.
        int[][] body = [[0, 1, 2], [2, 3, 4], [4, 5], [5, 6, 7, 8], [8, 9], [9, 10, 11], [11, 0]];
        var front = Piece(Front, new Vec2(0, 0), 1,
            [new(0, 0), new(150, 3), new(292, 16), new(256, 290), new(200, 520), new(238, 716), new(192, 746), new(176, 812), new(194, 890), new(76, 930), new(52, 868), new(0, 836)],
            body, new Vec2(36, 90), 330);
        var back = Piece(Back, new Vec2(760, 0), -1,
            [new(0, 0), new(150, 3), new(288, 16), new(254, 290), new(200, 520), new(236, 716), new(200, 750), new(188, 822), new(202, 894), new(80, 934), new(48, 916), new(0, 908)],
            body, new Vec2(64, 90), 330);
        var sleeve = Piece(Sleeve, new Vec2(860, 180), 1,
            [new(46, 0), new(274, 0), new(320, 420), new(284, 440), new(232, 506), new(162, 534), new(92, 510), new(38, 444), new(0, 420)],
            [[0, 1], [1, 2], [2, 3, 4, 5, 6, 7, 8], [8, 0]], new Vec2(250, 80), 260);
        var facing = Piece(Facing, new Vec2(1020, 830), 1,
            [new(0, 0), new(88, 32), new(126, 130), new(76, 146), new(52, 84), new(0, 52)],
            [[0, 1, 2], [2, 3], [3, 4, 5], [5, 0]], new Vec2(108, 96), 34);
        var pocket = Piece(Pocket, new Vec2(1230, 820), 1,
            [new(0, 24), new(70, 0), new(140, 24), new(140, 160), new(0, 160)],
            [[0, 1], [1, 2], [2, 3], [3, 4], [4, 0]], new Vec2(112, 46), 90);

        // Pinzas: la del pecho, en el costado, y la de la espalda, en el hombro.
        Do(Darts.Create(doc, front.Id, front.Lines[2], new Vec2(222, 634), new Vec2(120, 676), 24, 100, 0, DartPress.TowardA, true, DartAxis.Square));
        Do(Darts.Create(doc, back.Id, back.Lines[4], new Vec2(760 - 140, 914), new Vec2(760 - 132, 820), 12, 80, 0, DartPress.TowardA, true, DartAxis.Square));

        // Piquetes de la manga y de las sisas, y dónde va el bolsillo.
        foreach (var along in new[] { 70.0, 140 })
        {
            Do(new AddNotchCommand(front.Id, front.Lines[3], along));
            Do(new AddNotchCommand(sleeve.Id, sleeve.Lines[2], doc.LineLength(doc.FindLine(sleeve.Lines[2])!) - along));
        }
        Do(new AddNotchCommand(back.Id, back.Lines[3], 70));
        Do(new AddNotchCommand(sleeve.Id, sleeve.Lines[2], doc.LineLength(doc.FindLine(sleeve.Lines[2])!) / 2));
        foreach (var at in new Vec2[] { new(110, 440), new(200, 440) }) Do(new AddDrillCommand(front.Id, at, 3));

        // Dobladillos anchos.
        foreach (var (piece, line) in new[] { (front.Id, front.Lines[0]), (back.Id, back.Lines[0]), (sleeve.Id, sleeve.Lines[0]), (pocket.Id, pocket.Lines[3]) })
            Do(new SetSeamCommand(piece, doc.FindPiece(piece)!.EdgeIndexOf(line), piece == pocket.Id ? 25 : piece == sleeve.Id ? 40 : 30));

        // Tallas: cada pieza crece de ancho y de alto.
        double[] Each(double mm) => [.. Enumerable.Repeat(mm, doc.Sizes.StepCount)];
        Do(QuickGrade.Make(doc, [front.Id], Each(10), Each(9), false, new Vec2(0, 0)));
        Do(QuickGrade.Make(doc, [back.Id], Each(10), Each(9), false, new Vec2(1, 0)));
        Do(QuickGrade.Make(doc, [sleeve.Id], Each(12), Each(7), false, new Vec2(0.5, 0)));
        Do(QuickGrade.Make(doc, [facing.Id], Each(3), Each(2), false, new Vec2(0, 0)));

        // El delantero y su vista van al lomo: se dibuja la mitad.
        Do(PieceEdits.MakeMirrored(doc, front.Id, front.Lines[6], MirrorNotches.None));
        Do(PieceEdits.MakeMirrored(doc, facing.Id, facing.Lines[3], MirrorNotches.None));

        if (cuts) Do(new SetModelCommand(new GarmentModel("V-104", "Vestido con manga y bolsillo", [new Fabric("Principal", 1500), new Fabric("Forro", 1400)], new Dictionary<int, PieceCut>
        {
            [front.Id] = new("Principal", 1, false, null), [back.Id] = new("Principal", 2, true, null), [sleeve.Id] = new("Principal", 2, true, null),
            [facing.Id] = new("Principal", 1, false, null), [pocket.Id] = new("Principal", 2, true, null),
        }, [])));
        return doc;
    }
}

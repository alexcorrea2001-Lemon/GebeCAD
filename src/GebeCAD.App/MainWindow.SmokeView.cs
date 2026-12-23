using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.48: manga base, caminar contra varias, separar, ver solo unas piezas, ocultar líneas, grupos, piquete doble y comparar con antes.</summary>
public partial class MainWindow
{
    private void RunViewSmokeTest(Func<string, string?> shot)
    {
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"Manga base, ver y comprobar: {what} {MessageText.Text}");
        }
        void Settle()
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            UpdateLayout();
        }
        void Picture(string name, Vec2? mouse = null)
        {
            UpdateHint();
            Settle();
            if (mouse is { } at)
            {
                Surface.SimulateMove(Surface.View.WorldToScreen(at));
                Surface.InvalidateVisual();
                UpdateLayout();
            }
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        PatternDocument Doc() => editor.Document;
        void Move(Vec2 at) => Surface.SimulateMove(Surface.View.WorldToScreen(at));
        void Click(Vec2 at)
        {
            var s = Surface.View.WorldToScreen(at);
            Surface.SimulateMove(s);
            Surface.Simulate(MouseButton.Left, true, s);
            Surface.Simulate(MouseButton.Left, false, s);
        }
        Vec2 On(int line, double part = 0.4) => Polyline.AtDistance(Doc().LinePolyline(Doc().FindLine(line)!), Doc().LineLength(Doc().FindLine(line)!) * part).Point;
        double Length(params int[] lines) => CurveReshape.Length(Doc(), lines);
        (int Piece, IReadOnlyList<int> Lines) Draw(string name, double x, int way)
        {
            Vec2[] points = [.. new Vec2[] { new(0, 0), new(250, 0), new(255, 420), new(222, 436), new(205, 480), new(200, 545), new(208, 640), new(84, 668), new(62, 614), new(0, 592) }.Select(p => new Vec2(x + way * p.X, p.Y))];
            int[][] outline = [[0, 1], [1, 2], [2, 3, 4, 5, 6], [6, 7], [7, 8, 9], [9, 0]];
            var draw = AddGeometryCommand.WithCorners(points, [.. outline.Select(l => (l.Length > 2 ? LineKind.Curve : LineKind.Straight, (IReadOnlyList<VertexRef>)[.. l.Select(VertexRef.New)], (IReadOnlyCollection<int>)[]))], name);
            Must(draw);
            Must(PieceEdits.CreateTrace(Doc(), draw.CreatedLineIds, [], null, 10, name));
            var id = Doc().Pieces[^1].Id;
            Must(new SetGrainCommand(id, new Vec2(x + way * 110, 120), new Vec2(x + way * 110, 370)));
            return (id, draw.CreatedLineIds);
        }

        var saved = Doc();
        SetValueMode(false);
        editor.Reset(new PatternDocument());
        var (front, back) = (Draw("Delantero", 0, 1), Draw("Espalda", 580, -1));
        Must(new AddNotchCommand(front.Piece, front.Lines[2], 90));
        Must(new AddNotchCommand(back.Piece, back.Lines[2], 85));
        Must(new AddNotchCommand(back.Piece, back.Lines[2], 97));
        Must(QuickGrade.Make(Doc(), [front.Piece, back.Piece], [10, 10, 10, 10], [6, 6, 6, 6], false, new Vec2(0.5, 0)));

        // Manga base: la sisa de cada pieza y un clic para ponerla.
        Surface.FitToDocument();
        Surface.View.ZoomAt(new Vec2(0, Surface.ActualHeight / 2), 0.55);
        Execute("baseSleeve");
        var sleeve = (BaseSleeveTool)tools["baseSleeve"];
        Click(On(front.Lines[2]));
        Picture("manga-base-sisa.png");
        sleeve.Finish();
        Click(On(back.Lines[2]));
        sleeve.Finish();
        sleeve.Inputs.Values[3] = "1";
        Move(new Vec2(660, 0));
        Picture("manga-base.png", new Vec2(660, 0));
        Click(new Vec2(660, 0));
        sleeve.Inputs.Values[3] = "";
        Expect(Doc().Pieces is [_, _, { Name: "Manga", Notches.Count: 4, Internals.Count: 1 }], "no salió la manga con sus cuatro piquetes y el codo.");
        var made = Doc().Pieces[2];
        var cap = made.Edges[0].LineId;
        var ease = Length(cap) - Length(front.Lines[2], back.Lines[2]);
        Expect(ease is > 10 and < 35, $"la copa mide {ease:0.0} mm más que la sisa.");
        Expect(MessageText.Text.Contains("embeber"), "no dice el embebido.");
        GradingToggle.IsChecked = true;
        Execute("select");
        editor.ClearSelection();
        Surface.FitToDocument();
        Picture("manga-base-hecha.png");
        GradingToggle.IsChecked = false;

        // Caminar la manga contra el delantero y la espalda, sin juntarlos.
        Execute("walkSeveral");
        var walk = (WalkSeveralTool)tools["walkSeveral"];
        // Como se cose: de la axila del delantero al hombro, y del hombro a la axila de la espalda. La manga, desde la axila del delantero.
        Click(On(front.Lines[2], 0.2));
        Click(On(back.Lines[2], 0.8));
        Picture("caminar-varias-elegir.png", new Vec2(290, 150));
        walk.Finish();
        Click(On(cap, 0.1));
        walk.Finish();
        Picture("caminar-varias.png", On(back.Lines[2], 0.7));
        walk.Inputs.Values[1] = "3";
        Click(On(back.Lines[2], 0.6));
        walk.Inputs.Values[1] = "0";
        Expect(Doc().FindPiece(back.Piece)!.Notches.Count == 3 && Doc().FindPiece(made.Id)!.Notches.Count == 5, "no puso el piquete en las dos.");
        editor.Undo.Undo();

        // Piquete doble, a la vez en las dos piezas que se tocan por el costado.
        Must(PieceMoves.MatchEdge(Doc(), back.Piece, back.Lines[1], front.Lines[1]));
        Execute("notch");
        var notch = (NotchTool)tools["notch"];
        notch.Inputs.Values[3] = "1";
        notch.Inputs.Options[2] = true;
        Click(On(front.Lines[1], 0.6));
        Picture("piquete-doble.png", On(front.Lines[1], 0.3));
        Expect(Doc().FindPiece(front.Piece)!.Notches.Count == 3 && Doc().FindPiece(back.Piece)!.Notches.Count == 4, "el piquete doble no salió en las dos piezas.");
        notch.Inputs.Values[3] = "";
        notch.Inputs.Options[2] = false;

        // Separar: se montan todas y quedan repartidas.
        Must(PieceMoves.Move(Doc(), made.Id, new Vec2(-500, 60)));
        Execute("select");
        editor.ClearSelection();
        Execute("separatePieces");
        Picture("separar.png");
        var boxes = Doc().Pieces.Select(p => Doc().PieceCutLine(p)).Select(c => (L: c.Min(p => p.X), R: c.Max(p => p.X), B: c.Min(p => p.Y), T: c.Max(p => p.Y))).ToArray();
        for (var i = 0; i < boxes.Length; i++)
            for (var j = i + 1; j < boxes.Length; j++)
                Expect(boxes[i].R < boxes[j].L || boxes[j].R < boxes[i].L || boxes[i].T < boxes[j].B || boxes[j].T < boxes[i].B, "siguen montadas.");

        // Grupo: al mover una se van las dos.
        Vec2 Center(int id) => PieceMoves.Center(Doc(), id);
        MakeGroup([front.Piece, back.Piece], "Cuerpo");
        Expect(GroupsBox.Visibility == System.Windows.Visibility.Visible, "no sale la tarjeta de los grupos.");
        var (was, far) = (Center(back.Piece), Center(made.Id));
        Execute("movePiece");
        var move = (MovePieceTool)tools["movePiece"];
        Click(Center(front.Piece));
        Picture("grupo-mover.png", Center(front.Piece) + new Vec2(60, -80));
        (move.Inputs.Values[0], move.Inputs.Values[1]) = ("3", "0");
        move.Submit();
        (move.Inputs.Values[0], move.Inputs.Values[1]) = ("", "");
        Expect((Center(back.Piece) - was).NearlyEquals(new Vec2(30, 0), 1e-6) && Center(made.Id).NearlyEquals(far, 1e-9), "el grupo no se movió junto.");
        ChooseGroup("Cuerpo");
        Expect(ChosenPieces().Count == 2, "«Elegir» no elige el grupo entero.");

        // Trabajar solo en una, y ver solo una.
        editor.SelectPiece(front.Piece);
        editor.Undo.MarkSaved();
        Execute("focusPieces");
        Expect(!editor.Undo.IsDirty, "ver solo una pieza pide guardar el patrón.");
        Expect(viewBadge.Text.Contains("Delantero") && editor.HitLine(Surface.View.WorldToScreen(On(cap)), Surface.View) is null, "se dejan tocar las demás.");
        Expect(Doc().Model.CutOf(made.Id) is { Quantity: 2, Pairs: true }, "la manga no se corta dos veces.");
        Picture("trabajar-en-una.png");
        Execute("hideLines");
        Click(On(front.Lines[4]));
        Expect(Doc().HiddenLines.Count == 1 && viewBadge.Text.Contains("1 línea oculta"), "no se ocultó la línea.");
        Execute("onlyPieces");
        Picture("ver-solo.png");
        Expect(Doc().OthersHidden, "no se ve solo esa.");
        Execute("zoomReal");
        Expect(Surface.View.PixelsPerMm is > 1.4 and < 13, "el tamaño real no tiene sentido.");
        Execute("select");
        editor.SelectPiece(front.Piece);
        Execute("zoomPiece");
        Execute("showLines");
        Execute("allPieces");
        Expect(viewBadge.Text.Length == 0 && Doc().HiddenGeometry().Lines.Count == 0, "no vuelve a verse todo.");

        // Comparar con antes: la axila baja, el bajo se alarga y sobra un piquete.
        editor.SelectPiece(front.Piece);
        Execute("snapshotPiece");
        Expect(Doc().SnapshotOf(front.Piece) is not null && Doc().SnapshotOf(back.Piece) is null, "no se guardó cómo estaba.");
        var under = Doc().FindLine(front.Lines[2])!.StartPointId;
        Must(new MovePointCommand(under, new Vec2(8, -18)));
        Must(LineEdits.Translate(Doc(), front.Lines[0], new Vec2(0, -25)));
        Must(new RemoveNotchCommand(front.Piece, 0));
        Must(PieceMoves.Move(Doc(), front.Piece, new Vec2(15, 40)));
        editor.SelectPiece(front.Piece);
        var compare = NewCompareWindow() ?? throw new InvalidOperationException("Comparar con antes: no se abre.");
        compare.ShowActivated = false;
        compare.Show();
        compare.Hover(2);
        compare.UpdateLayout();
        if (shot("comparar.png") is { } light) SaveWindowImage(compare, light);
        Expect(compare.Rows == 6 && compare.Fact(0).StartsWith("2,5", StringComparison.Ordinal), $"compara {compare.Rows} líneas y dice {compare.Fact(0)}.");
        compare.Close();
        Must(PieceCompare.Take(Doc(), [back.Piece], "23/12/2026 18:00"));
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        compare = NewCompareWindow()!;
        compare.ShowActivated = false;
        compare.Show();
        compare.UpdateLayout();
        if (shot("comparar-oscuro.png") is { } dark) SaveWindowImage(compare, dark);
        compare.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);

        editor.Reset(saved);
        Surface.FitToDocument();
    }
}

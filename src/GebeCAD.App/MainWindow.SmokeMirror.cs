using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.49: piezas simétricas, copiar pinza, taladros metidos, alargar hasta otra línea, recortar todas, rejilla y regla.</summary>
public partial class MainWindow
{
    private void RunMirrorSmokeTest(Func<string, string?> shot)
    {
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"Piezas simétricas y detalles: {what} {MessageText.Text}");
        }
        void Picture(string name, Vec2? mouse = null)
        {
            UpdateHint();
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            UpdateLayout();
            if (mouse is { } at)
            {
                Surface.SimulateMove(Surface.View.WorldToScreen(at));
                Surface.InvalidateVisual();
                UpdateLayout();
            }
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        PatternDocument Doc() => editor.Document;
        void Click(Vec2 at)
        {
            var s = Surface.View.WorldToScreen(at);
            Surface.SimulateMove(s);
            Surface.Simulate(MouseButton.Left, true, s);
            Surface.Simulate(MouseButton.Left, false, s);
        }
        (int Piece, IReadOnlyList<int> Lines) Draw(string name, double x, params Vec2[] inside)
        {
            Vec2[] points = [.. new Vec2[] { new(0, 0), new(250, 0), new(255, 420), new(222, 436), new(205, 480), new(200, 545), new(208, 640), new(84, 668), new(62, 614), new(0, 592) }.Concat(inside).Select(p => p + new Vec2(x, 0))];
            int[][] outline = [[0, 1], [1, 2], [2, 3, 4, 5, 6], [6, 7], [7, 8, 9], [9, 0]];
            for (var i = 0; i + 1 < inside.Length; i += 2) outline = [.. outline, [10 + i, 11 + i]];
            var draw = AddGeometryCommand.WithCorners(points, [.. outline.Select(l => (l.Length > 2 ? LineKind.Curve : LineKind.Straight, (IReadOnlyList<VertexRef>)[.. l.Select(VertexRef.New)], (IReadOnlyCollection<int>)[]))], name);
            Must(draw);
            Must(PieceEdits.CreateTrace(Doc(), [.. draw.CreatedLineIds.Take(6)], [.. draw.CreatedLineIds.Skip(6)], null, 10, name));
            var id = Doc().Pieces[^1].Id;
            Must(new SetGrainCommand(id, new Vec2(x + 40, 120), new Vec2(x + 40, 370)));
            return (id, draw.CreatedLineIds);
        }
        double Width(PatternDocument doc, int piece)
        {
            var cut = doc.PieceCutLine(doc.FindPiece(piece)!);
            return cut.Max(p => p.X) - cut.Min(p => p.X);
        }

        var saved = Doc();
        SetValueMode(false);
        editor.Reset(new PatternDocument());
        var front = Draw("Delantero", 0, new(90, 430), new(180, 430), new(-30, 250), new(253, 250));
        Must(new AddNotchCommand(front.Piece, front.Lines[2], 90));
        Must(new AddDrillCommand(front.Piece, new Vec2(130, 340), 3));
        Must(QuickGrade.Make(Doc(), [front.Piece], [10, 10, 10, 10], [6, 6, 6, 6], false, new Vec2(0, 0)));

        // Recortar de una vez lo que se sale (la línea de cadera asoma por el centro).
        Surface.FitToDocument();
        Surface.View.ZoomAt(new Vec2(Surface.ActualWidth * 0.75, Surface.ActualHeight / 2), 0.85);
        Surface.View.Pan(new Vec2(120, 0));
        Execute("clipLine");
        tools["clipLine"].Inputs!.Options[0] = true;
        Picture("recortar-todas.png", new Vec2(120, 180));
        Click(new Vec2(120, 180));
        tools["clipLine"].Inputs!.Options[0] = false;
        Expect(Math.Abs(Doc().LineLength(Doc().FindLine(front.Lines[7])!) - 253) < 1, "no recortó la línea que se salía.");

        // Simétrica: se señala el centro y sale la otra mitad.
        Execute("unfold");
        var mirror = tools["unfold"].Inputs!;
        mirror.Values[1] = "1";
        Picture("simetrica-antes.png", new Vec2(0, 330));
        Click(new Vec2(0, 330));
        mirror.Values[1] = "0";
        Expect(Doc().IsMirrored(Doc().FindPiece(front.Piece)!) && Doc().FindPiece(front.Piece)!.Notches.Count == 3, "no quedó simétrica con sus dos piquetes en el lomo.");
        Expect(Math.Abs(Width(Doc().Whole, front.Piece) - 530) < 1, $"entera mide {Width(Doc().Whole, front.Piece):0} mm.");
        editor.SelectPiece(front.Piece);
        Execute("select");
        Picture("simetrica.png", new Vec2(120, 560));
        Expect(PieceInfoText.Text.StartsWith("Simétrica", StringComparison.Ordinal), "la ficha no dice que es simétrica.");

        // Un clic en la otra mitad elige la pieza; y al mover el bajo, cambian las dos.
        editor.ClearSelection();
        Click(new Vec2(-120, 300));
        Expect(editor.SelectedPieceId == front.Piece, "al hacer clic en la otra mitad no se elige.");
        Must(new MovePointCommand(Doc().FindLine(front.Lines[0])!.EndPointId, new Vec2(60, 0)));
        Expect(Math.Abs(Width(Doc().Whole, front.Piece) - 640) < 6, $"al abrir el bajo, entera mide {Width(Doc().Whole, front.Piece):0} mm.");
        // Lo que la rompería se avisa.
        Expect(editor.TryExecute(new MovePointCommand(Doc().FindLine(front.Lines[0])!.EndPointId, new Vec2(-500, 0))) is { } why && why.Contains("lomo", StringComparison.Ordinal), "deja pasar el contorno al otro lado del lomo.");
        GradingToggle.IsChecked = true;
        editor.ClearSelection();
        Surface.FitToDocument();
        Picture("simetrica-tallas.png");
        GradingToggle.IsChecked = false;

        // Sale entera al imprimir y en la marcada.
        var sheet = PiecePlotting.Build(Doc(), PiecePlot.Default, DateTime.Now);
        Expect(sheet.Items.Single() is var item && Math.Max(item.Max.X - item.Min.X, item.Max.Y - item.Min.Y) > 630, "al imprimir no sale entera.");

        // Una pinza con sus taladros metidos hacia dentro, y la misma en otra pieza, al revés.
        var back = Draw("Espalda", 520);
        Must(Darts.Create(Doc(), front.Piece, front.Lines[1], new Vec2(275, 300), new Vec2(140, 380), 28, 130, 0, DartPress.TowardA, true, DartAxis.Free));
        Execute("copyDart");
        Surface.FitToDocument();
        var dart = Doc().FindPiece(front.Piece)!.Darts[0];
        Click(Polyline.AtDistance(Doc().LinePolyline(Doc().FindLine(dart.LegALineId)!), 60).Point);
        tools["copyDart"].Inputs!.Options[0] = true;
        Picture("copiar-pinza.png", new Vec2(772, 250));
        Click(new Vec2(772, 250));
        tools["copyDart"].Inputs!.Options[0] = false;
        Expect(Doc().FindPiece(back.Piece)!.Darts.Count == 1 && Doc().FindPiece(back.Piece)!.Drills.Count == 1, "no copió la pinza a la espalda.");
        Execute("dart");
        var made = tools["dart"].Inputs!;
        (made.Values[0], made.Values[1], made.Values[6], made.Options[2]) = ("3", "11", "1", true);
        Click(new Vec2(650, 0));
        Picture("pinza-taladros.png", new Vec2(650, 90));
        Click(new Vec2(650, 90));
        (made.Values[0], made.Values[1], made.Values[6], made.Options[2]) = ("", "", "", false);
        Expect(Doc().FindPiece(back.Piece)!.Drills.Count == 4, "la pinza no lleva sus tres taladros.");

        // Alargar hasta la línea que tiene delante.
        var loose = Construct.Line((null, new Vec2(560, 480)), (null, new Vec2(640, 480)));
        Must(loose);
        Execute("changeLength");
        tools["changeLength"].Inputs!.Options[1] = true;
        Picture("alargar-hasta.png", new Vec2(632, 480));
        Click(new Vec2(632, 480));
        tools["changeLength"].Inputs!.Options[1] = false;
        Expect(Doc().LineLength(Doc().Lines[^1]) > 140, $"no llegó al contorno: mide {Doc().LineLength(Doc().Lines[^1]):0.0}.");

        // Por las dos puntas a la vez (0.54).
        var both = Construct.Line((null, new Vec2(560, 520)), (null, new Vec2(640, 520)));
        Must(both);
        Execute("changeLength");
        (tools["changeLength"].Inputs!.Options[2], tools["changeLength"].Inputs!.Values[0]) = (true, "2");
        Picture("largo-dos-puntas.png", new Vec2(632, 520));
        Click(new Vec2(632, 520));
        Expect(Math.Abs(Doc().LineLength(Doc().Lines[^1]) - 120) < 0.01, $"Cambiar largo por las dos puntas: mide {Doc().LineLength(Doc().Lines[^1]):0.0}.");
        tools["changeLength"].Inputs!.Values[0] = "";
        Click(new Vec2(655, 520));
        Click(new Vec2(680, 520));
        Expect(Math.Abs(Doc().LineLength(Doc().Lines[^1]) - 160) < 0.5, $"Cambiar largo por las dos puntas con el ratón: mide {Doc().LineLength(Doc().Lines[^1]):0.0}.");
        tools["changeLength"].Inputs!.Options[2] = false;
        for (var i = 0; i < 3; i++) editor.Undo.Undo();

        // La marcada, con la pieza entera.
        var marker = new Placement(new MarkerInstance(front.Piece, Doc().Sizes.BaseIndex, 0), Vec2.Zero, false, false);
        var shape = MarkerGeometry.PlacedShape(Doc(), Doc().Marker, marker);
        Expect(Math.Max(shape.Max(v => v.X) - shape.Min(v => v.X), shape.Max(v => v.Y) - shape.Min(v => v.Y)) > 630, "en la marcada no sale entera.");
        MarkerModeButton.IsChecked = true;
        Execute("mkAllDown");
        MarkerArea.FitToFabric();
        Picture("simetrica-marcada.png");
        MarkerModeButton.IsChecked = false;

        // Pegar a la rejilla: cada 5 cm, un punto cae en el cruce.
        var (snap, step) = (editor.SnapGridMm, editor.GridStepMm);
        (editor.SnapGridMm, editor.GridStepMm, Surface.GridStepMm) = (50, 50, 50);
        Execute("point");
        Click(new Vec2(-431, 88));
        Expect(Doc().Points.Any(p => p.Position.NearlyEquals(new Vec2(-450, 100), 1e-6)), "el punto no cayó en la rejilla.");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        editor.SelectPiece(front.Piece);
        Execute("select");
        Picture("simetrica-oscuro.png", new Vec2(-200, 200));
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        (editor.SnapGridMm, editor.GridStepMm, Surface.GridStepMm) = (snap, step, step);

        // Entera, cada lado por su cuenta.
        Execute("unfold");
        mirror.Values[0] = "1";
        Click(new Vec2(-120, 520));
        mirror.Values[0] = "0";
        Expect(!Doc().IsMirrored(Doc().FindPiece(front.Piece)!) && Math.Abs(Width(Doc(), front.Piece) - 640) < 8 && Doc().FindPiece(front.Piece)!.Darts.Count == 2, "no la sacó entera.");

        editor.Reset(saved);
        Surface.FitToDocument();
    }
}

using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.47: medidas de la prenda, curva en varias piezas, sisa y manga, tira, volante y entretela, con el ratón.</summary>
public partial class MainWindow
{
    private void RunSewnSmokeTest(Func<string, string?> shot)
    {
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"Medidas y varias piezas: {what} {MessageText.Text}");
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
            Settle();
            if (mouse is { } at)
            {
                // Al pintar puede colarse la posición del ratón de verdad.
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
        Vec2 Middle(int line) => Polyline.AtDistance(Doc().LinePolyline(Doc().FindLine(line)!), Doc().LineLength(Doc().FindLine(line)!) * 0.4).Point;
        void Type(ToolInputs inputs, int index, string text) => inputs.Values[index] = text;

        // Una camisa: delantero, espalda y manga.
        (int Piece, IReadOnlyList<int> Lines, IReadOnlyList<int> Points) Draw(string name, Vec2[] points, int[][] lines, Vec2 grain)
        {
            var draw = AddGeometryCommand.WithCorners(points, [.. lines.Select(l => (l.Length > 2 ? LineKind.Curve : LineKind.Straight, (IReadOnlyList<VertexRef>)[.. l.Select(VertexRef.New)], (IReadOnlyCollection<int>)[]))], name);
            Must(draw);
            Must(PieceEdits.CreateTrace(Doc(), draw.CreatedLineIds, [], null, 10, name));
            var id = Doc().Pieces[^1].Id;
            Must(new SetGrainCommand(id, grain, grain + new Vec2(0, 250)));
            return (id, draw.CreatedLineIds, draw.CreatedPointIds);
        }
        Vec2[] Body(double x, int way) => [.. new Vec2[] { new(0, 0), new(250, 0), new(255, 420), new(206, 468), new(196, 550), new(208, 640), new(84, 668), new(62, 614), new(0, 592) }.Select(p => new Vec2(x + way * p.X, p.Y))];
        int[][] outline = [[0, 1], [1, 2], [2, 3, 4, 5], [5, 6], [6, 7, 8], [8, 0]];
        var saved = Doc();
        SetValueMode(false);
        editor.Reset(new PatternDocument());
        var front = Draw("Delantero", Body(0, 1), outline, new Vec2(110, 120));
        var back = Draw("Espalda", Body(580, -1), outline, new Vec2(470, 120));
        // La copa, como la del libro de patronaje: plana en las axilas y arriba, y recta en medio.
        Vec2[] capShape = [new(0, 0), new(32, 1), new(60, 13), new(83, 40), new(98, 66), new(113, 92), new(138, 122), new(180, 136), new(225, 128), new(253, 100), new(286, 63), new(318, 25), new(339, 5), new(360, 0)];
        var sleeve = Draw("Manga", [new(700, 0), new(960, 0), .. capShape.Reverse().Select(p => p + new Vec2(650, 400))], [[0, 1], [1, 2], [.. Enumerable.Range(2, 14)], [15, 0]], new Vec2(830, 80));
        Must(QuickGrade.Make(Doc(), [front.Piece, back.Piece, sleeve.Piece], [10, 10, 10, 10], [6, 6, 6, 6], false, new Vec2(0.5, 0)));
        Must(new AddNotchCommand(front.Piece, front.Lines[2], 100));
        Surface.FitToDocument();
        Surface.View.ZoomAt(new Vec2(Surface.ActualWidth / 2, Surface.ActualHeight / 2), 0.85);

        // Medidas: la primera, con la tabla vacía; se toman dos y se compara con lo pedido.
        var window = NewMeasuresWindow();
        window.ShowActivated = false;
        window.Show();
        measuresWindow = window;
        window.Closed += (_, _) => measuresWindow = null;
        window.UpdateLayout();
        if (shot("medidas-vacia.png") is { } empty) SaveWindowImage(window, empty);
        Execute("takeMeasure");
        var measure = (TakeMeasureTool)tools["takeMeasure"];
        measure.Prepare("Bajo", null);
        Type(measure.Inputs, 2, "2");
        Click(Middle(front.Lines[0]));
        Click(Middle(back.Lines[0]));
        measure.Finish();
        Expect(Doc().Measures is [{ Name: "Bajo", Times: 2, Parts.Count: 2 }], "no tomó el bajo.");
        measure.Prepare("Largo de manga", null);
        (measure.Inputs.Values[1], measure.Inputs.Values[2]) = ("3", "1");
        Click(new Vec2(830, 536));
        Click(new Vec2(700, 0));
        Expect(Doc().Measures.Count == 2, "no tomó el largo de manga.");
        measure.Prepare("Sisa", null);
        (measure.Inputs.Values[1], measure.Inputs.Values[2]) = ("0", "1");
        Click(Middle(front.Lines[2]));
        Click(Middle(back.Lines[2]));
        measure.Finish();
        window.UpdateLayout();
        Expect(window.CellText(0, 2) == Units.Format(1000) && window.CellText(0, 4) == Units.Format(1000 + 80 * 250.0 / 255), $"el bajo dice {window.CellText(0, 2)} y {window.CellText(0, 4)}.");
        Must(new MovePointCommand(sleeve.Points[8], new Vec2(0, 10)));
        Expect(window.CellText(1, 2) == Units.Format(546), $"la tabla no cambió con el patrón: {window.CellText(1, 2)}.");
        editor.Undo.Undo();
        window.Comparing = true;
        foreach (var (size, text) in new[] { ("36", "92"), ("38", "96"), ("40", "100"), ("42", "102"), ("44", "106") }) window.Change(0, m => m with { Wanted = new Dictionary<string, double>(m.Wanted) { [size] = Units.TryParse(text, out var mm) ? mm : 0 } });
        window.Point(0);
        window.UpdateLayout();
        if (shot("medidas.png") is { } full) SaveWindowImage(window, full);
        Expect(Surface.MeasureShown is { Shapes.Count: 2 }, "no señala el bajo en el dibujo.");
        Picture("medidas-dibujo.png");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        window.Refresh(force: true);
        window.UpdateLayout();
        if (shot("medidas-oscuro.png") is { } dark) SaveWindowImage(window, dark);
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        window.Close();
        Expect(measuresWindow is null && Surface.MeasureShown is null, "al cerrar la tabla sigue señalando.");

        // Curva en varias piezas: la axila baja 1 cm en las dos.
        Execute("reshapeCurve");
        var reshape = (ReshapeCurveTool)tools["reshapeCurve"];
        Click(Middle(front.Lines[2]));
        Click(Middle(back.Lines[2]));
        reshape.Finish();
        Click(new Vec2(255, 420));
        Move(new Vec2(262, 380));
        Picture("curva-varias.png", new Vec2(262, 380));
        Type(reshape.Inputs, 0, "0");
        Type(reshape.Inputs, 1, "-1");
        reshape.Submit();
        (reshape.Inputs.Values[0], reshape.Inputs.Values[1]) = ("", "");
        Expect(Math.Abs(Doc().FindPoint(front.Points[2])!.Position.Y - 410) < 1e-6 && Math.Abs(Doc().FindPoint(back.Points[2])!.Position.Y - 410) < 1e-6, "la axila no bajó en las dos piezas.");
        editor.Undo.Undo();

        // Sisa y manga: lo mismo, y la copa crece lo que la sisa.
        double Length(params int[] lines) => CurveReshape.Length(Doc(), lines);
        var ease = Length(sleeve.Lines[2]) - Length(front.Lines[2], back.Lines[2]);
        Execute("armholeSleeve");
        var both = (ArmholeSleeveTool)tools["armholeSleeve"];
        Click(Middle(front.Lines[2]));
        Click(Middle(back.Lines[2]));
        both.Finish();
        // Tres puntos en la sisa: la axila va con el ratón y los dos hombros se quedan quietos.
        Click(new Vec2(255, 420));
        Type(both.Inputs, 3, "4");
        Click(new Vec2(208, 640));
        Click(new Vec2(580 - 208, 640));
        Picture("sisa-manga-puntos.png");
        both.Finish();
        Click(Middle(sleeve.Lines[2]));
        both.Finish();
        // Y en la copa, las axilas bajan y lo alto hace lo que falte para que case.
        Type(both.Inputs, 3, "2");
        Type(both.Inputs, 4, "100");
        Click(new Vec2(650, 400));
        Type(both.Inputs, 4, "");
        Click(new Vec2(830, 536));
        Picture("sisa-manga-copa.png");
        both.Finish();
        Move(new Vec2(255, 395));
        Picture("sisa-manga.png", new Vec2(255, 395));
        Type(both.Inputs, 0, "0");
        Type(both.Inputs, 1, "-2");
        both.Submit();
        (both.Inputs.Values[0], both.Inputs.Values[1], both.Inputs.Values[3]) = ("", "", "0");
        var now = Length(sleeve.Lines[2]) - Length(front.Lines[2], back.Lines[2]);
        Expect(Math.Abs(Doc().FindPoint(front.Points[2])!.Position.Y - 400) < 1e-6 && Math.Abs(now - ease) < 0.1, $"la copa medía {ease:0.0} mm más que la sisa y ahora {now:0.0}.");
        Expect(new[] { 2, 15 }.All(i => Math.Abs(Doc().FindPoint(sleeve.Points[i])!.Position.Y - 380) < 1e-6), "no bajaron las dos axilas de la manga.");
        Expect(Math.Abs(Doc().FindPoint(sleeve.Points[3])!.Position.Y - 385) < 1.5, "la copa ya no sale plana de la axila.");
        Picture("sisa-manga-hecha.png");

        // Una tira para el escote y un volante de capa para el bajo de la manga.
        Execute("strip");
        var strip = (StripTool)tools["strip"];
        Click(Middle(front.Lines[4]));
        Click(Middle(back.Lines[4]));
        strip.Finish();
        Move(new Vec2(100, -160));
        Picture("tira.png", new Vec2(100, -160));
        Click(new Vec2(100, -160));
        Expect(Doc().Pieces[^1] is { Name: "Tira", Notches.Count: 1 } made && Math.Abs(Doc().LineLength(Doc().FindLine(made.Edges[0].LineId)!) - Length(front.Lines[4], back.Lines[4])) < 0.01, "la tira no mide lo que el escote.");
        Type(strip.Inputs, 0, "2");
        Type(strip.Inputs, 1, "8");
        Click(Middle(sleeve.Lines[0]));
        strip.Finish();
        Click(new Vec2(720, -260));
        Expect(Doc().Pieces[^1] is { Name: "Volante", Edges.Count: 4 }, "no salió el volante.");
        (strip.Inputs.Values[0], strip.Inputs.Values[1]) = ("0", "3");

        // Entretela del delantero entero y una franja en el bajo de la espalda.
        Execute("fusible");
        var fusible = (FusibleTool)tools["fusible"];
        Move(new Vec2(110, 300));
        Picture("entretela.png", new Vec2(110, 300));
        Click(new Vec2(110, 300));
        Expect(Doc().Pieces[^1].Name == "Entretela Delantero" && Doc().Model.CutOf(Doc().Pieces[^1].Id)?.Fabric == "Entretela", "no salió la entretela.");
        Type(fusible.Inputs, 1, "4");
        Click(Middle(back.Lines[0]));
        Picture("entretela-franja.png");
        fusible.Finish();
        Expect(Doc().Pieces[^1] is { Name: "Entretela Espalda", Edges.Count: 4 }, "no salió la franja.");
        Type(fusible.Inputs, 1, "");
        Surface.FitToDocument();
        GradingToggle.IsChecked = true;
        Execute("select");
        Picture("piezas-cosidas.png");
        GradingToggle.IsChecked = false;

        editor.Reset(saved);
        Surface.FitToDocument();
    }
}

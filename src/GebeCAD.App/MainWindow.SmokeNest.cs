using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.46: escalado rápido, juntar tallas, taladro que crece y DXF con todas sus tallas (dibujadas y con tabla de reglas).</summary>
public partial class MainWindow
{
    private void RunNestSmokeTest(Func<string, string?> shot)
    {
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"Tallas de una vez: {what} {MessageText.Text}");
        }
        void Settle()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        }
        void Picture(Window window, string name)
        {
            window.UpdateLayout();
            Settle();
            if (shot(name) is { } path) SaveWindowImage(window, path);
        }
        T Shown<T>(T window) where T : Window
        {
            window.ShowActivated = false;
            window.Show();
            return window;
        }
        PatternDocument Doc() => editor.Document;

        // Un delantero con escote, hombro y sisa; «k» lo hace más grande o más pequeño.
        int Front(string name, double k, Vec2 at, int way = 1)
        {
            Vec2 V(double a, double b) => new(at.X + way * a * k, at.Y + b * (1 + (k - 1) * 0.6));
            var draw = AddGeometryCommand.WithCorners([V(0, 0), V(250, 0), V(246, 210), V(262, 420), V(214, 470), V(200, 560), V(212, 640), V(84, 668), V(66, 612), V(0, 590)],
                [.. new[] { new[] { 0, 1 }, new[] { 1, 2, 3 }, new[] { 3, 4, 5, 6 }, new[] { 6, 7 }, new[] { 7, 8, 9 }, new[] { 9, 0 } }
                    .Select(l => (l.Length > 2 ? LineKind.Curve : LineKind.Straight, (IReadOnlyList<VertexRef>)[.. l.Select(VertexRef.New)], (IReadOnlyCollection<int>)[]))], name);
            Must(draw);
            var inner = Construct.Line((null, V(60, 380)), (null, V(180, 380)));
            Must(inner);
            Must(PieceEdits.CreateTrace(Doc(), draw.CreatedLineIds, inner.CreatedLineIds, null, 10, name));
            var id = Doc().Pieces[^1].Id;
            Must(new AddNotchCommand(id, draw.CreatedLineIds[1], 200 * k));
            Must(new AddDrillCommand(id, V(120, 300), 3));
            return id;
        }

        var saved = Doc();
        var grading = GradingToggle.IsChecked;
        SetValueMode(false);
        editor.Reset(new PatternDocument());
        var front = Front("Delantero", 1, new Vec2(0, 0));
        var back = Front("Espalda", 1.05, new Vec2(700, 0), way: -1);
        var small = Construct.Rectangle(new Vec2(800, 0), 60, 120);
        Must(small);
        Must(new CreatePieceCommand(small.CreatedLineIds, "Presilla"));
        editor.SelectPiece(front);

        // Escalado rápido.
        var quick = Shown(NewQuickGradeWindow());
        quick.SameBoxes[0].Text = "1";
        quick.SameBoxes[1].Text = "0,6";
        quick.StepBoxes[0][3].Text = "1,5";
        Expect(quick.SameBoxes[0].Text.Length == 0, "con saltos distintos sigue diciendo que son iguales.");
        Expect(quick.Result(0, 4) is var wide && Units.TryParse(wide, out var mm) && Math.Abs(mm - 287) < 0.2, $"la 44 mide {quick.Result(0, 4)} de ancho y son 28,7.");
        quick.StepBoxes[1][0].Text = "mucho";
        Expect(!quick.Apply() && quick.Says.Contains("mucho"), "deja escalar con algo que no es un número. " + quick.Says);
        quick.StepBoxes[1][0].Text = "0,6";
        Picture(quick, "escalado-rapido.png");
        quick.Choose(new Vec2(0, 0));
        Expect(quick.Apply(), "no escaló. " + quick.Says);
        quick.Close();
        var corner = Doc().FindLine(Doc().FindPiece(front)!.Edges[0].LineId)!.PointIds;
        Expect(corner.Any(p => Doc().FindPoint(p)!.Grade is null) && corner.Any(p => Doc().FindPoint(p)!.Grade is { } g && Math.Abs(g[3].X - 15.0 * 250 / 262) < 0.05), "el crecimiento no quedó en los puntos.");
        Must(QuickGrade.Make(Doc(), [back], [10, 10, 10, 10], [6, 6, 6, 6], false, new Vec2(1, 0)));

        // Un taladro que crece: se escribe, se coge y otro clic en él.
        Surface.FitToDocument();
        Execute("drill");
        var drill = (DrillTool)tools["drill"];
        void Click(Vec2 at)
        {
            var s = Surface.View.WorldToScreen(at);
            Surface.Simulate(MouseButton.Left, true, s);
            Surface.Simulate(MouseButton.Left, false, s);
        }
        var spot = Doc().FindPiece(front)!.Drills[0].Position;
        Click(spot);
        Expect(drill.Inputs.Values[1].Length > 0, "al coger el taladro no enseña lo que crece.");
        (drill.Inputs.Values[1], drill.Inputs.Values[2]) = ("0,5", "0,2");
        Click(spot);
        Expect(Doc().FindPiece(front)!.Drills is [{ Grade: { } steps } still] && steps.All(s => s.NearlyEquals(new Vec2(5, 2), 1e-6)) && still.Position == spot, "el taladro no quedó con lo escrito.");
        (drill.Inputs.Values[1], drill.Inputs.Values[2]) = ("", "");
        Execute("select");

        // DXF con todas las tallas dibujadas; la presilla solo viene en la base.
        var folder = Path.Combine(Path.GetTempPath(), "gebecad-humo", "tallas");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        var nest = Path.Combine(folder, "Blusa.dxf");
        var blocks = AamaDxf.Write(Doc(), new DxfOptions(DxfFlavor.Aama, true, "Blusa"), DateTime.Now).Split("  0\nBLOCK\n");
        File.WriteAllText(nest, string.Join("  0\nBLOCK\n", blocks.Where((b, i) => i == blocks.Length - 1 || !b.Contains("\nPresilla_") || b.Contains("\nPresilla_40"))), Encoding.Latin1);
        var open = Shown(new ImportDxfWindow(nest) { Owner = this });
        Expect(open.Read is { Pieces.Count: 3 } read && read.Pieces.Single(p => p.Name == "Delantero") is { Sizes: 5, Warnings.Count: 0 } && read.Pieces.Single(p => p.Name == "Presilla").Warnings.Count == 1,
            "el DXF con todas las tallas no salió como era.");
        Picture(open, "importar-dxf.png");
        open.Close();

        var export = NewExportDxfWindow().Window;
        Shown(export);
        Picture(export, "exportar-dxf.png");
        export.Close();

        // Y la base con su tabla de reglas al lado: la encuentra sola.
        var ruled = Path.Combine(folder, "Vestido.dxf");
        var (dxf, rules) = AamaDxf.WriteWithRules(Doc(), new DxfOptions(DxfFlavor.Aama, false, "Vestido"), DateTime.Now);
        File.WriteAllText(ruled, dxf, Encoding.Latin1);
        File.WriteAllText(Path.ChangeExtension(ruled, ".rul"), rules, Encoding.Latin1);
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        open = Shown(new ImportDxfWindow(ruled) { Owner = this });
        Expect(open.Read!.Document is { GradeRules.Count: > 3 } with && with.Pieces.Count == 3, "no leyó la tabla de reglas de al lado.");
        Picture(open, "importar-dxf-reglas-oscuro.png");
        open.Close();
        quick = Shown(NewQuickGradeWindow());
        quick.SameBoxes[0].Text = "4";
        Picture(quick, "escalado-rapido-oscuro.png");
        quick.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        editor.Reset(open.Read.Document);
        GradingToggle.IsChecked = true;
        Surface.FitToDocument();
        Settle();
        if (shot("dxf-abierto.png") is { } opened) SaveScreenshot(opened);

        // Juntar tallas: tres delanteros sueltos y una pieza que no tiene que ver.
        editor.Reset(new PatternDocument());
        Front("Delantero 38", 0.96, new Vec2(-500, 0));
        var main = Front("Delantero 40", 1, new Vec2(0, 0));
        Front("Delantero 42", 1.045, new Vec2(500, 0));
        Front("Espalda 40", 1.1, new Vec2(1200, 0), way: -1);
        editor.SelectPiece(main);
        var join = Shown(NewNestPiecesWindow());
        Expect(join.Parts.Count == 2 && join.Parts.ContainsKey(1) && join.Parts.ContainsKey(3), $"propone {join.Parts.Count} tallas y son 2.");
        Expect(join.Says.StartsWith("Todas las tallas casan", StringComparison.Ordinal), join.Says);
        Picture(join, "juntar-tallas.png");
        join.Put(4, Doc().Pieces.Single(p => p.Name == "Espalda 40").Id);
        Picture(join, "juntar-tallas-aviso.png");
        join.Put(4, null);
        Expect(join.Apply(), "no las juntó.");
        join.Close();
        Expect(Doc().Pieces.Count == 2 && Doc().FindPiece(main) is { Edges.Count: 6 }, "las piezas sueltas siguen ahí.");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        editor.Undo.Undo();
        join = Shown(NewNestPiecesWindow());
        Picture(join, "juntar-tallas-oscuro.png");
        join.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);

        GradingToggle.IsChecked = grading;
        Execute("select");
        editor.Reset(saved);
        Surface.FitToDocument();
    }
}

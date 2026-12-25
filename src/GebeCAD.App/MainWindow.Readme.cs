using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>Las capturas del README (1.0.0), con un vestido inventado. Se sacan en GitHub, con «--smoke-test --capturas-readme».</summary>
public partial class MainWindow
{
    /// <summary>Ventanas que ya preparan las pruebas de humo y que también salen en el README.</summary>
    private static readonly string[] FromSmoke = ["digitalizar-foto.png", "orden.png", "costo.png", "medidas.png", "patrones.png", "importar-dxf.png", "escalado-rapido.png"];

    internal void SaveReadmeShots(string folder)
    {
        Directory.CreateDirectory(folder);
        StampPieces.Now = () => new DateTime(2026, 1, 2, 10, 30, 0);
        ShotScale = 2;
        Chrome.ThemeManager.Apply(AppTheme.Light);
        (WindowState, Left, Top, Width, Height) = (WindowState.Normal, 0, 0, 1380, 860);
        UpdateLayout();
        Console.WriteLine($"Ventana: {ActualWidth:0} × {ActualHeight:0}");
        var wrong = new List<string>();
        void Try(string what, Action scene)
        {
            try
            {
                scene();
            }
            catch (Exception e)
            {
                wrong.Add($"{what}: {e}");
            }
        }
        string? Only(string name) => FromSmoke.Contains(name) ? Path.Combine(folder, name) : null;

        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
        void Settle()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            UpdateLayout();
        }
        // Lo que se quiere ver, por debajo de la tarjeta de ayuda si la hay.
        void Frame(Vec2 min, Vec2 max, double top = 0)
        {
            Settle();
            Surface.View.FitTo(min, max, Surface.ActualWidth, Surface.ActualHeight - top, 46);
            Surface.View.Pan(new Vec2(0, top));
            Surface.InvalidateVisual();
            Settle();
        }
        Vec2 S(Vec2 at) => Surface.View.WorldToScreen(at);
        void Click(Vec2 at)
        {
            Surface.SimulateMove(S(at));
            Surface.Simulate(MouseButton.Left, true, S(at));
            Surface.Simulate(MouseButton.Left, false, S(at));
        }
        void Picture(string name, Vec2? mouse = null)
        {
            toast.Hide();
            Settle();
            if (mouse is { } at)
            {
                Surface.SimulateMove(S(at));
                Surface.InvalidateVisual();
                UpdateLayout();
            }
            SaveScreenshot(Path.Combine(folder, name));
        }
        PatternDocument Doc() => editor.Document;
        PieceEntity Named(string name) => Doc().Pieces.First(p => p.Name == name);
        void Open(PieceFillMode fill, bool cuts = false)
        {
            PatternModeButton.IsChecked = true;
            SetValueMode(false);
            GradingToggle.IsChecked = false;
            editor.Reset(ExampleDress.Build(cuts));
            filePath = @"C:\Patrones\Vestido de verano.gbc";
            settings.PieceFill = fill;
            ApplySettings(settings, Core.Input.LengthUnit.Cm);
            Execute("select");
            OnEditorChanged();
        }

        // La portada, en claro y en oscuro.
        Try("portada", () =>
        {
            Open(PieceFillMode.Piece);
            ribbon.SelectedTab = "Dibujar";
            guide.CloseGuide();
            editor.SelectPiece(Named(ExampleDress.Front).Id);
            Frame(new Vec2(-300, -30), new Vec2(1400, 980));
            Picture("portada.png");
            Chrome.ThemeManager.Apply(AppTheme.Dark);
            Settle();
            Picture("portada-oscura.png");
        });
        Chrome.ThemeManager.Apply(AppTheme.Light);

        // Dibujar: una sisa a medio hacer sobre la base.
        Try("dibujar", () =>
        {
            Open(PieceFillMode.None);
            editor.Reset(new PatternDocument());
            Must(Construct.Rectangle(new Vec2(0, 0), 260, 440));
            foreach (var y in new[] { 250.0, 330 }) Must(Construct.Line((null, new Vec2(0, y)), (null, new Vec2(260, y))));
            Must(Construct.Line((null, new Vec2(76, 440)), (null, new Vec2(200, 402))));
            Must(Construct.Curve([(null, new Vec2(0, 345)), (null, new Vec2(52, 376)), (null, new Vec2(76, 440))]));
            ribbon.SelectedTab = "Dibujar";
            Frame(new Vec2(-120, 200), new Vec2(420, 460), 80);
            Execute("curve");
            foreach (var at in new Vec2[] { new(200, 402), new(182, 322), new(204, 274) }) Click(at);
            Picture("dibujar.png", new Vec2(258, 251));
            tools["curve"].Cancel();
        });

        // Costuras: esquinas en espejo en la bocamanga y dobladillo ancho.
        Try("costuras", () =>
        {
            Open(PieceFillMode.Piece);
            ribbon.SelectedTab = "Pieza";
            Frame(new Vec2(850, 110), new Vec2(1190, 330), 80);
            Execute("seamCorner");
            void Corner(string name, Vec2 at)
            {
                tools["seamCorner"].Inputs!.Values[0] = $"{Array.FindIndex(CornerNames.List, x => x.Name == name)}";
                BuildToolInputs(tools["seamCorner"].Inputs);
                Settle();
                Click(at);
                Settle();
            }
            Corner("Biselada", new Vec2(1134, 180));
            Corner("Espejo", new Vec2(906, 180));
            Picture("costuras.png", new Vec2(906, 180));
        });

        // Pinzas: la del pecho se lleva al hombro.
        Try("pinzas", () =>
        {
            Open(PieceFillMode.Piece);
            ribbon.SelectedTab = "Confección";
            Frame(new Vec2(-80, 480), new Vec2(420, 960), 80);
            Execute("transferDart");
            var piece = Named(ExampleDress.Front);
            var dart = piece.Darts[0];
            Click(Polyline.AtDistance(Doc().LinePolyline(Doc().FindLine(dart.LegALineId)!), 50).Point);
            Picture("pinzas.png", new Vec2(135, 910));
        });

        // Tallas: todas a la vista y el escalado de un punto.
        Try("tallas", () =>
        {
            Open(PieceFillMode.None);
            ribbon.SelectedTab = "Tallas";
            guide.CloseGuide();
            GradingToggle.IsChecked = true;
            var shoulder = Doc().Points.MinBy(p => p.Position.DistanceTo(new Vec2(194, 890)))!;
            editor.SelectPoint(shoulder.Id);
            Frame(new Vec2(-400, -70), new Vec2(1420, 990));
            Picture("tallas.png");
            GradingToggle.IsChecked = false;
        });

        // Medir: la manga camina por la sisa.
        Try("caminar", () =>
        {
            Open(PieceFillMode.Piece);
            ribbon.SelectedTab = "Medir";
            Frame(new Vec2(-60, 480), new Vec2(640, 960), 80);
            Execute("walk");
            Click(new Vec2(238, 716));
            Surface.View.FitTo(new Vec2(800, 400), new Vec2(1300, 760), Surface.ActualWidth, Surface.ActualHeight, 46);
            Click(new Vec2(860, 600));
            Frame(new Vec2(-60, 480), new Vec2(640, 960), 80);
            var armhole = Doc().Lines.First(l => l.PointIds.Count == 4 && Doc().LinePolyline(l)[0].NearlyEquals(new Vec2(238, 716), 1));
            Picture("caminar.png", Polyline.AtDistance(Doc().LinePolyline(armhole), 105).Point);
            tools["walk"].Cancel();
        });

        // Marcada: tres tallas colocadas solas.
        Try("marcada", () =>
        {
            Open(PieceFillMode.None, cuts: true);
            MarkerModeButton.IsChecked = true;
            Must(new SetMarkerCommand(Doc().Marker with { FabricWidthMm = 1500, SizeQuantities = [0, 1, 1, 1, 0] }, "Orden"));
            var laid = MarkerGeometry.PlaceAll(Doc(), Doc().Marker, new AutoPlacing(TimeSpan.FromSeconds(25)));
            Must(new SetMarkerCommand(laid.Marker, "Colocar sola"));
            Console.WriteLine($"Marcada: {MarkerGeometry.Unplaced(Doc(), Doc().Marker).Count} sin colocar, {MarkerGeometry.EfficiencyPercent(Doc(), Doc().Marker):0.0} %");
            BuildMarkerPanel();
            Settle();
            var length = MarkerGeometry.Length(Doc(), Doc().Marker);
            MarkerArea.View.FitTo(new Vec2(0, 0), new Vec2(length + 330, 1500), MarkerArea.ActualWidth, MarkerArea.ActualHeight - 62, 48);
            MarkerArea.View.OffsetPx += new Vec2(0, 62);
            MarkerArea.InvalidateVisual();
            Picture("marcada.png");
            PatternModeButton.IsChecked = true;
        });

        // Imprimir: todas las tallas en el rollo.
        Try("imprimir", () =>
        {
            Open(PieceFillMode.None, cuts: true);
            settings.PiecePlot = PiecePlot.Default with { Sizes = PlotSizes.All, PaperWidthMm = 1600 };
            var window = NewPlotWindow(sheets: false);
            window.ShowActivated = false;
            window.Show();
            Settle();
            SaveWindowImage(window, Path.Combine(folder, "imprimir.png"));
            window.Close();
            settings.PiecePlot = null;
        });

        editor.Reset(new PatternDocument());
        filePath = null;
        settings.PieceFill = PieceFillMode.None;
        ApplySettings(settings, Core.Input.LengthUnit.Cm);
        Try("foto", () => RunPhotoSmokeTest(Only));
        Try("orden", () => RunOrderSmokeTest(Only));
        Try("costo", () => RunProductionSmokeTest(Only));
        Try("medidas", () => RunSewnSmokeTest(Only));
        Try("tallas de una vez", () => RunNestSmokeTest(Only));
        Try("patrones", () => RunLibrarySmokeTest(Only));
        foreach (var w in wrong) Console.Error.WriteLine(w);
    }
}

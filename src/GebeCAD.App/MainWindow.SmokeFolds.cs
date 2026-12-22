using System.Windows.Input;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.38: plegar una pieza para comprobarla, medir con ella plegada y desplegarla.</summary>
public partial class MainWindow
{
    private void RunFoldSmokeTest(Func<string, string?> shot)
    {
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"{what} {MessageText.Text}");
        }
        void Picture(string name)
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        void Move(double x, double y) => Surface.SimulateMove(Surface.View.WorldToScreen(new Vec2(x, y)));
        void Click(double x, double y)
        {
            var at = Surface.View.WorldToScreen(new Vec2(x, y));
            Surface.SimulateMove(at);
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }
        PatternDocument Doc() => editor.Document;
        PieceEntity Front() => Doc().Pieces.First(p => p.Name == "Delantero");
        FoldedView Seen(string what) => editor.Folded(Front()) ?? throw new InvalidOperationException($"{what}: no se ve plegada. {MessageText.Text}");
        void Fresh(string id)
        {
            editor.Reset(ReviewPattern());
            Surface.FitToDocument();
            Execute(id);
        }

        var saved = Doc();
        SetValueMode(false);

        // Por una línea de dentro.
        Fresh("foldLine");
        Click(95, 210);
        Move(100, 60);
        Picture("plegar-linea-previa.png");
        Click(100, 60);
        Expect(Seen("Plegar por una línea").FoldLines.Count == 1, "Plegar por una línea: faltan dobleces.");
        Move(-60, -60);
        Picture("plegar-linea.png");
        // Medir de un punto que no se ha movido a otro de la parte plegada, donde se ve.
        var corner = Seen("Plegar").Points.Values.OrderBy(p => p.X).First();
        Execute("measure");
        Click(70, 430);
        Click(corner.X + 0.4, corner.Y - 0.4);
        Expect(MessageText.Text.Contains(Units.Format(corner.DistanceTo(new Vec2(70, 430))), StringComparison.Ordinal), "Medir en la parte plegada: no coge su punto.");
        // Con la línea: se queda entera, de borde a borde, además de la que había.
        Execute("unfoldKeep");
        Click(150, 330);
        Expect(Doc().FoldOf(Front().Id) is null && Front().Internals.Count == 2, "Desplegar con línea: no dejó la línea.");

        // Una línea con otra: el costado con el centro, y en todas las tallas.
        Fresh("foldLines");
        Click(0, 120);
        Click(250, 95);
        Click(30, 120);
        Expect(Seen("Plegar línea con línea").Panels.Count == 2, "Plegar línea con línea: no son dos partes.");
        Surface.ShowGrading = true;
        Move(-60, -60);
        Picture("plegar-lineas-tallas.png");
        Surface.ShowGrading = false;
        Execute("unfoldView");
        Click(200, 100);
        Expect(Doc().FoldOf(Front().Id) is null && Front().Internals.Count == 1, "Desplegar: dejó algo.");

        Fresh("foldPoints");
        Click(70, 430);
        Click(190, 400);
        Expect(Seen("Plegar punto con punto").Points.Values.Any(p => p.DistanceTo(new Vec2(70, 430)) < 0.01), "Plegar punto con punto: no caen juntos.");
        Surface.FitToDocument();
        Move(-60, -60);
        Picture("plegar-puntos.png");

        Fresh("foldEdge");
        Click(0, 350);
        Click(240, 15);
        Click(150, 350);
        Expect(Seen("Plegar por dos puntos").FoldLines.Count == 1, "Plegar por dos puntos: faltan dobleces.");
        Surface.FitToDocument();
        Move(-60, -60);
        Picture("plegar-borde.png");

        Fresh("foldDartView");
        var apex = Doc().FindPoint(Front().Darts[0].ApexPointId)!.Position;
        Click(apex.X, apex.Y);
        Expect(Seen("Plegar una pinza").Panels.Count == 2, "Plegar una pinza: no son dos partes.");
        Move(-60, -60);
        Picture("plegar-pinza.png");

        Fresh("foldPleat");
        tools["foldPleat"].Inputs!.Values[0] = "1";
        foreach (var x in new[] { 50.0, 74, 165, 189 }) Click(x, 60);
        tools["foldPleat"].Inputs!.Values[0] = "0";
        Expect(Seen("Plegar dos pliegues").FoldLines.Count == 4, "Plegar dos pliegues: faltan dobleces.");
        Move(-60, -60);
        Picture("plegar-pliegues.png");
        // Ya plegada, no se pliega otra vez.
        Click(50, 60);
        Expect(MessageText.Text.Contains("ya está plegada", StringComparison.Ordinal), "Plegar dos veces: no lo dijo.");
        editor.Undo.Undo();
        Expect(Doc().FoldOf(Front().Id) is null, "Deshacer: sigue plegada.");

        Execute("select");
        editor.Reset(saved);
        Surface.FitToDocument();
        UpdateLayout();
    }
}

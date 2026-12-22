using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.30: las herramientas de líneas, con el ratón simulado.</summary>
public partial class MainWindow
{
    private void RunLinesSmokeTest(Func<string, string?> shot)
    {
        void Fail(string message) => throw new InvalidOperationException($"{message} {MessageText.Text}");
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) Fail(error);
        }
        void Picture(string name)
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(double x, double y)
        {
            Surface.Simulate(MouseButton.Left, true, S(x, y));
            Surface.Simulate(MouseButton.Left, false, S(x, y));
        }
        int Draw(double x1, double y1, double x2, double y2)
        {
            var c = Construct.Line((null, new Vec2(x1, y1)), (null, new Vec2(x2, y2)));
            Must(c);
            return c.CreatedLineIds[0];
        }
        PatternDocument Doc() => editor.Document;
        PieceEntity P() => Doc().Pieces[0];
        double Area() => Math.Abs(Polygon.SignedArea(Doc().PieceSewLine(P())));
        Vec2 Start(int id) => Doc().FindPoint(Doc().FindLine(id)!.StartPointId)!.Position;
        Vec2 End(int id) => Doc().FindPoint(Doc().FindLine(id)!.EndPointId)!.Position;
        void Expect(bool ok, string what)
        {
            if (!ok) Fail(what);
        }

        var saved = Doc();
        editor.Reset(new PatternDocument());
        SetValueMode(false);
        var rect = Construct.Rectangle(new Vec2(0, 0), 160, 100);
        Must(rect);
        Must(new CreatePieceCommand(rect.CreatedLineIds, "Pieza", 10));
        var inner = Draw(20, 60, 140, 60);
        var curve = Construct.Curve([(null, new Vec2(200, 0)), (null, new Vec2(220, 40)), (null, new Vec2(240, 10)), (null, new Vec2(260, 40)), (null, new Vec2(280, 0))]);
        Must(curve);
        var bar = Draw(200, 60, 280, 60);
        var wall = Draw(200, 90, 280, 90);
        Surface.FitToDocument();

        // Cambiar contorno: la línea de dentro se alarga y pasa a ser el lado de arriba; intercambiada, la vieja queda dentro.
        Execute("replaceLine");
        Click(80, 60);
        Surface.SimulateMove(S(80, 100));
        Picture("cambiar-contorno.png");
        Click(80, 100);
        Expect(Math.Abs(Area() - 9600) < 1 && P().Internals.Count == 0, $"Reemplazar: área {Area():0}.");
        editor.Undo.Undo();
        tools["replaceLine"].Inputs!.Values[0] = "1";
        Click(80, 60);
        Click(80, 100);
        Expect(Math.Abs(Area() - 9600) < 1 && P().Internals.Count == 3, $"Intercambiar: {P().Internals.Count} internas.");
        tools["replaceLine"].Inputs!.Values[0] = "0";
        editor.Undo.Undo();
        Must(new DeleteLineCommand(inner));

        // Redondear esquina con radio 2.
        Execute("roundCorner");
        tools["roundCorner"].Inputs!.Values[0] = "2";
        Click(160, 0);
        Expect(P().Edges.Count == 5 && Math.Abs(Area() - (16000 - 85.84)) < 1, $"Redondear esquina: área {Area():0.0}.");
        tools["roundCorner"].Inputs!.Values[0] = "";
        Click(0, 100);
        Click(0, 70);
        Expect(P().Edges.Count == 6, "Redondear esquina con el ratón: no la redondeó.");

        // Recortar: la línea se sale por la izquierda.
        var long_ = Draw(-30, 50, 90, 50);
        Execute("clipLine");
        Click(40, 50);
        Expect(Math.Abs(Start(long_).X) < 0.01, $"Recortar: empieza en {Start(long_)}.");

        // Círculo de radio 1,5 dentro de la pieza, con taladro.
        Execute("circle");
        var circle = tools["circle"].Inputs!;
        (circle.Values[0], circle.Values[2]) = ("1,5", "1");
        Click(120, 40);
        Expect(P().Internals.Count == 2 && P().Drills.Count == 1, "Círculo con taladro: no salió dentro de la pieza.");
        (circle.Values[0], circle.Values[2]) = ("", "0");
        circle.Values[1] = "4";
        Click(60, 0);
        Click(0, 30);
        Click(15, 15);
        var touching = Doc().LinePolyline(Doc().Lines[^1]).Concat(Doc().LinePolyline(Doc().Lines[^2])).ToArray();
        Expect(Math.Abs(touching.Min(p => p.X)) < 0.1 && Math.Abs(touching.Min(p => p.Y)) < 0.1, "Círculo tangente a dos líneas: no las toca.");
        editor.Undo.Undo();
        circle.Values[1] = "0";

        // Paralela por dentro, hasta los costados.
        Execute("parallel");
        var parallel = tools["parallel"].Inputs!;
        (parallel.Values[0], parallel.Options[0]) = ("2,5", true);
        Click(60, 0);
        Click(60, 20);
        var inside = Doc().Lines[^1].Id;
        Expect(Math.Abs(Start(inside).X) < 0.01 && Math.Abs(Start(inside).Y - 25) < 0.01, $"Paralela hasta las vecinas: empieza en {Start(inside)}.");
        (parallel.Values[0], parallel.Options[0]) = ("", false);

        // Suavizar dos veces y aplanar.
        var wave = curve.CreatedLineIds[0];
        double Rough() => Doc().LineLength(Doc().FindLine(wave)!);
        var before = Rough();
        Execute("smoothLine");
        Click(220, 40);
        Picture("suavizar.png");
        tools["smoothLine"].Submit();
        var once = Rough();
        tools["smoothLine"].Submit();
        Expect(once < before && Rough() < once, $"Suavizar: {before:0} → {once:0} → {Rough():0}.");
        Execute("flattenLine");
        Click(200, 0);
        tools["flattenLine"].Submit();
        Expect(Doc().FindLine(wave)!.PointIds.Count == 2, "Aplanar: la línea no quedó recta.");

        // Empalme, tangente, perpendicular entre dos puntos y paralela desigual.
        var count = Doc().Lines.Count;
        Execute("blend");
        Click(250, 0);
        Click(279, 12);
        Expect(Doc().Lines.Count == count + 1 && End(Doc().Lines[^1].Id).Y > 5, "Empalme: no se abrió.");
        Execute("tangent");
        tools["tangent"].Inputs!.Values[0] = "3";
        Click(220, 0);
        Click(190, 5);
        Expect(Doc().Lines.Count == count + 2 && Math.Abs(End(Doc().Lines[^1].Id).X - 190) < 1.5, "Tangente: no salió hacia la izquierda.");
        tools["tangent"].Inputs!.Values[0] = "";
        editor.Undo.Undo();
        Execute("perpendicular");
        tools["perpendicular"].Inputs!.Values[1] = "2";
        Click(200, 60);
        Click(280, 60);
        Click(243, 70);
        Expect(Math.Abs(End(Doc().Lines[^1].Id).X - 240) < 0.1, $"Perpendicular entre dos puntos: acaba en {End(Doc().Lines[^1].Id)}.");
        tools["perpendicular"].Inputs!.Values[1] = "0";
        editor.Undo.Undo();
        Execute("offsetUneven");
        Click(240, 60);
        Click(200, 60);
        Click(200, 65);
        Click(280, 60);
        Click(280, 75);
        Picture("paralela-desigual.png");
        tools["offsetUneven"].Finish();
        Expect(Math.Abs(Start(Doc().Lines[^1].Id).Y - 65) < 1 && Math.Abs(End(Doc().Lines[^1].Id).Y - 75) < 1, "Paralela desigual: no quedó donde se dijo.");
        editor.Undo.Undo();

        // Mover hasta topar, girar sobre un eje cualquiera, fijar y girar, y paralela a un eje.
        Execute("moveLine");
        tools["moveLine"].Inputs!.Options[1] = true;
        Click(240, 60);
        Click(240, 90);
        Click(240, 75);
        Expect(Math.Abs(Start(bar).Y - 90) < 0.01, $"Mover hasta topar: quedó en {Start(bar)}.");
        tools["moveLine"].Inputs!.Options[1] = false;
        editor.Undo.Undo();
        Execute("rotateLine");
        var rotate = tools["rotateLine"].Inputs!;
        rotate.Options[0] = true;
        Click(230, 60);
        Click(240, 60);
        rotate.Values[0] = "90";
        tools["rotateLine"].Submit();
        Expect(Math.Abs(Start(bar).X - 240) < 0.6 && Math.Abs(End(bar).X - 240) < 0.6, $"Girar sobre un eje: {Start(bar)} → {End(bar)}.");
        (rotate.Values[0], rotate.Options[0]) = ("", false);
        Execute("makeParallel");
        tools["makeParallel"].Inputs!.Values[0] = "1";
        Click(240, 30);
        Expect(Math.Abs(Start(bar).Y - End(bar).Y) < 0.01, "Hacer paralela al eje X: no quedó horizontal.");
        tools["makeParallel"].Inputs!.Values[0] = "0";
        Execute("setRotate");
        tools["setRotate"].Inputs!.Values[0] = "0";
        var grip = Start(bar);
        Click(grip.X, grip.Y);
        Click(200, 90);
        Expect(Start(bar).NearlyEquals(Start(wall), 0.01), $"Fijar: el punto quedó en {Start(bar)}.");
        tools["setRotate"].Inputs!.Values[0] = "";

        // Nombres.
        Execute("lineName");
        tools["lineName"].Inputs!.Values[0] = "BAJO";
        Click(60, 0);
        Expect(Doc().FindLine(rect.CreatedLineIds[0])!.Name == "BAJO", "Nombre de línea: no se puso.");
        Execute("copyLineNames");
        Click(60, 0);
        Click(60, 100);
        Expect(Doc().Lines.Count(l => l.Name == "BAJO") == 2, "Copiar nombres: no se copió.");
        editor.Undo.Undo();
        Execute("lineName");
        tools["lineName"].Inputs!.Values[0] = "ARRIBA";
        Click(60, 100);
        Picture("lineas.png");
        tools["lineName"].Inputs!.Values[0] = "";
        Execute("select");
        editor.Reset(saved);
    }
}

using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.32: repartir, juntar, trasladar con punto de giro, pinza con holgura, cambiar la boca, igualar y cerrar.</summary>
public partial class MainWindow
{
    private void RunDartMovesSmokeTest(Func<string, string?> shot)
    {
        void Fail(string message) => throw new InvalidOperationException($"{message} {MessageText.Text}");
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) Fail(error);
        }
        void Expect(bool ok, string what)
        {
            if (!ok) Fail(what);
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

        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        SetValueMode(false);
        var rect = Construct.Rectangle(new Vec2(0, 0), 300, 400);
        Must(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, "Delantero");
        Must(create);
        var id = create.CreatedId;
        Must(new SetGrainCommand(id, new Vec2(60, 60), new Vec2(60, 200)));
        PieceEntity P() => editor.Document.FindPiece(id)!;
        DartShape Shape(int i) => DartGeometry.Shape(editor.Document, P(), P().Darts[i]);
        double Area() => Math.Abs(Polygon.SignedArea(editor.Document.PieceSewLine(P())));
        Surface.FitToDocument();
        // Un poco más abajo, para que la guía no tape las pinzas en las capturas.
        Surface.View.OffsetPx += new Vec2(0, 80);

        // Pinza con el sitio escrito en Ini (la línea de arriba va de derecha a izquierda; está en el medio).
        Execute("dart");
        var dart = tools["dart"].Inputs!;
        (dart.Values[0], dart.Values[1], dart.Values[3]) = ("4", "15", "15");
        Click(200, 400);
        Click(150, 250);
        (dart.Values[0], dart.Values[1], dart.Values[3]) = ("", "", "");
        Expect(P().Darts.Count == 1 && Shape(0).MouthCenter.NearlyEquals(new Vec2(150, 400), 0.01), "Pinza con Ini: no está en el medio.");

        // Repartir la mitad en la misma línea y volver a juntarlas.
        var area = Area();
        Execute("spreadDart");
        var spread = tools["spreadDart"].Inputs!;
        spread.Values[0] = "50 %";
        Click(140, 325);
        Click(60, 400);
        Surface.SimulateMove(S(240, 400));
        Picture("pinza-repartir.png");
        tools["spreadDart"].Submit();
        Expect(P().Darts.Count == 2 && Math.Abs(Shape(1).MouthMm - 20) < 0.01, "Repartir pinza: no salieron dos de 2 cm.");
        Expect(Math.Abs(Area() - area) < 1, "Repartir pinza: cambió el área.");
        Execute("combineDart");
        var combine = tools["combineDart"].Inputs!;
        combine.Values[0] = "0";
        Click(65, 325);
        Click(155, 325);
        Expect(P().Darts.Count == 1 && Math.Abs(Shape(0).MouthMm - 40) < 0.01, "Juntar pinzas: no quedó una de 4 cm.");

        // Trasladar con punto de giro, línea quieta y punta con el ratón.
        Execute("transferDart");
        var transfer = tools["transferDart"].Inputs!;
        transfer.Values[0] = "2";
        transfer.Options[0] = transfer.Options[1] = transfer.Options[2] = true;
        Click(140, 325);
        Click(151, 200);
        Click(0, 300);
        Click(300, 150);
        Surface.SimulateMove(S(215, 170));
        Picture("pinza-trasladar.png");
        Click(215, 170);
        transfer.Values[0] = "";
        transfer.Options[0] = transfer.Options[1] = transfer.Options[2] = false;
        Expect(P().Darts.Count == 2 && Math.Abs(Shape(0).MouthMm - 20) < 1, "Trasladar una parte: no quedaron dos pinzas.");
        Expect(Shape(1).LengthMm is > 60 and < 110, $"Trasladar: la punta no quedó donde el ratón ({Shape(1).LengthMm:0}).");

        // Juntar en otra línea girando.
        Execute("combineDart");
        combine.Values[0] = "1";
        var from = Shape(1);
        var into = Shape(0);
        var (a, b) = ((from.Apex + from.MouthA) * 0.5, (into.Apex + into.MouthA) * 0.5);
        Click(a.X, a.Y);
        Surface.SimulateMove(S(b.X, b.Y));
        Picture("pinza-juntar.png");
        Click(b.X, b.Y);
        combine.Values[0] = "0";
        Expect(P().Darts.Count == 1, "Juntar pinzas girando: siguen las dos.");
        while (P().Darts.Count != 1 || Math.Abs(Area() - area) > 1 || Math.Abs(Shape(0).LengthMm - 150) > 0.01) editor.Undo.Undo();

        // Cambiar la boca por las dos patas cortando hasta el bajo.
        Execute("adjustDart");
        var adjust = tools["adjustDart"].Inputs!;
        adjust.Values[0] = "+50 %";
        adjust.Options[2] = true;
        Click(140, 325);
        Click(150, 0);
        Picture("pinza-boca.png");
        tools["adjustDart"].Submit();
        adjust.Values[0] = "";
        adjust.Options[2] = false;
        Expect(Math.Abs(Shape(0).MouthMm - 60) < 0.01 && Area() > area + 2000, $"Cambiar boca con holgura: boca {Shape(0).MouthMm:0.00}, área {Area():0}.");
        editor.Undo.Undo();
        adjust.Values[0] = "6";
        adjust.Values[2] = "1";
        Click(140, 325);
        tools["adjustDart"].Submit();
        adjust.Values[0] = "";
        adjust.Values[2] = "0";
        var s = Shape(0);
        var moved = s.MouthA.X < s.MouthB.X ? s.MouthA : s.MouthB;
        Expect(Math.Abs(s.MouthMm - 60) < 0.01 && Math.Abs(moved.X - 110) < 0.01, "Cambiar boca por una pata: no se movió solo esa.");

        // Igualar: clic en la punta, las dos al medio.
        Execute("equalDart");
        Click(150, 250);
        s = Shape(0);
        Expect(Math.Abs(s.Apex.DistanceTo(s.MouthA) - s.Apex.DistanceTo(s.MouthB)) < 1e-6, "Igualar patas: siguen distintas.");

        // Cerrar y volver a abrir.
        area = Area();
        Execute("foldDart");
        var leg = (s.Apex + s.MouthA) * 0.5;
        Surface.SimulateMove(S(leg.X, leg.Y));
        Click(leg.X, leg.Y);
        Expect(P().Darts.Count == 0 && P().Internals.Count == 3 && Area() > area, "Cerrar pinza: no se cerró.");
        Surface.SimulateMove(S(20, 20));
        Picture("pinza-cerrada.png");
        Click(leg.X, leg.Y);
        Expect(P().Darts.Count == 1 && P().Internals.Count == 0 && Math.Abs(Area() - area) < 1, "Abrir pinza: no se abrió.");

        // Pinza con holgura en una pieza limpia.
        while (P().Darts.Count > 0 || P().Internals.Count > 0) editor.Undo.Undo();
        Execute("dartFullness");
        Click(150, 400);
        Click(150, 250);
        Click(200, 0);
        Surface.SimulateMove(S(190, 400));
        Picture("pinza-holgura.png");
        Click(190, 400);
        Expect(P().Darts.Count == 1 && Math.Abs(Shape(0).MouthMm - 40) < 0.5 && Area() > 300 * 400, $"Pinza con holgura: {P().Darts.Count} pinzas, área {Area():0}.");
        Picture("pinza-holgura-hecha.png");

        Execute("select");
        editor.Reset(saved);
    }
}

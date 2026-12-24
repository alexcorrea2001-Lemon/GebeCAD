using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.33: cortar y abrir, holgura en línea y pliegues en serie.</summary>
public partial class MainWindow
{
    private void RunFullnessSmokeTest(Func<string, string?> shot)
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

        double Area(int i) => Math.Abs(Polygon.SignedArea(editor.Document.PieceSewLine(editor.Document.Pieces[i])));
        void Rectangle(double x, double y, double w, double h, string name)
        {
            var rect = Construct.Rectangle(new Vec2(x, y), w, h);
            Must(rect);
            Must(new CreatePieceCommand(rect.CreatedLineIds, name));
        }

        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        SetValueMode(false);
        Rectangle(0, 0, 300, 200, "Falda");
        Rectangle(0, 201, 300, 60, "Canesú");
        Surface.FitToDocument();
        Surface.View.OffsetPx += new Vec2(0, 60);

        // Cónica con el ratón: gira arriba y abre abajo.
        Execute("slash");
        var slash = tools["slash"].Inputs!;
        slash.Values[0] = "1";
        Click(150, 200);
        Click(150, 0);
        Surface.SimulateMove(S(190, 0));
        Picture("cortar-conica.png");
        Click(190, 0);
        Expect(Math.Abs(Area(0) - 60000 - 20 * Math.Sqrt(200 * 200 - 400)) < 5, $"Cónica: área {Area(0):0}.");
        editor.Undo.Undo();

        // Paralela escrita, dos cortes y dos piezas a la vez.
        slash.Values[0] = "0";
        slash.Values[1] = "2";
        slash.Options[0] = slash.Options[1] = true;
        Click(100, 261);
        Click(100, 0);
        Click(200, 261);
        Click(200, 0);
        tools["slash"].Finish();
        slash.Values[1] = "";
        slash.Options[0] = slash.Options[1] = false;
        Expect(Math.Abs(Area(0) - 68000) < 1 && Math.Abs(Area(1) - 60 * 340) < 1, $"Dos cortes y dos piezas: {Area(0):0} y {Area(1):0}.");
        Picture("cortar-dos-piezas.png");
        editor.Undo.Undo();

        // Variable, eligiendo la parte quieta.
        slash.Values[0] = "2";
        slash.Values[1] = "1";
        slash.Values[2] = "4";
        slash.Options[2] = true;
        Click(150, 200);
        Click(150, 0);
        Click(250, 100);
        slash.Values[0] = "0";
        slash.Values[1] = slash.Values[2] = "";
        slash.Options[2] = false;
        Expect(Area(0) > 64900 && Area(0) < 65100, $"Variable: área {Area(0):0}.");
        Expect(editor.Document.PieceSewLine(editor.Document.Pieces[0]).Any(p => p.NearlyEquals(new Vec2(300, 0), 0.01)), "Variable: se movió la parte elegida como quieta.");
        editor.Undo.Undo();

        // Holgura en línea: el bajo crece 10 cm y la cintura no.
        Execute("fullness");
        var fullness = tools["fullness"].Inputs!;
        fullness.Values[0] = "10";
        Click(100, 0);
        Click(100, 200);
        Surface.SimulateMove(S(0, 100));
        Picture("holgura-en-linea.png");
        Click(0, 100);
        fullness.Values[0] = "";
        Expect(editor.Document.Pieces[0].Edges.Select(e => editor.Document.LineLength(editor.Document.FindLine(e.LineId)!)).Any(l => Math.Abs(l - 400) < 1), "Holgura en línea: el bajo no mide 40.");
        editor.Undo.Undo();

        // La misma, solo hasta una línea de dentro (0.54): de ella para arriba no cambia nada.
        var hip = AddGeometryCommand.WithCorners([new(40, 120), new(260, 120)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)], [])], "x");
        Must(hip);
        var whole = editor.Document.Pieces[0].Id;
        Must(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.FindPiece(whole)!.WithInternals([new InternalLine(hip.CreatedLineIds[0], false)]));
            return b;
        }));
        Execute("fullness");
        fullness.Values[0] = "10";
        Click(100, 0);
        Click(100, 120);
        Surface.SimulateMove(S(0, 60));
        Picture("holgura-hasta-dentro.png");
        Click(0, 60);
        fullness.Values[0] = "";
        Expect(Math.Abs(Area(0) - (60000 + 100 * 120 / 2)) < 1 && editor.Document.Pieces[0].Edges.Count == 5, $"Holgura hasta una línea de dentro: área {Area(0):0}.");
        editor.Undo.Undo();
        editor.Undo.Undo();
        editor.Undo.Undo();

        // Tres pliegues de una vez.
        Execute("pleat");
        var pleat = tools["pleat"].Inputs!;
        (pleat.Values[0], pleat.Values[3], pleat.Values[4]) = ("1", "3", "4");
        Click(170, 0);
        Surface.SimulateMove(S(170, 200));
        Picture("pliegues-serie.png");
        Click(170, 200);
        (pleat.Values[0], pleat.Values[3], pleat.Values[4]) = ("", "", "");
        Expect(editor.Document.Pieces[0].Pleats.Count == 3 && Math.Abs(Area(0) - 72000) < 1, $"Pliegues en serie: {editor.Document.Pieces[0].Pleats.Count}, área {Area(0):0}.");
        Picture("pliegues-serie-hechos.png");

        editor.Undo.Undo();

        // Pliegue sobre una línea de dentro: el segundo clic dice hacia dónde se abre.
        var inner = AddGeometryCommand.WithCorners([new(150, 60), new(150, 140)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)], [])], "x");
        Must(inner);
        var skirt = editor.Document.Pieces[0].Id;
        Must(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.FindPiece(skirt)!.WithInternals([new InternalLine(inner.CreatedLineIds[0], false)]));
            return b;
        }));
        pleat.Values[0] = "1";
        Click(150, 100);
        Click(50, 100);
        pleat.Values[0] = "";
        Expect(editor.Document.Pieces[0].Pleats.Count == 1 && editor.Document.PieceSewLine(editor.Document.Pieces[0]).Any(p => p.NearlyEquals(new Vec2(-20, 0), 0.01)),
            "Pliegue sobre una línea de dentro: no se abrió hacia el lado del clic.");

        Execute("select");
        editor.Reset(saved);
    }
}

using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.34: piezas por medidas, vista, extraer, cortar, unir, doblar y encoger.</summary>
public partial class MainWindow
{
    private void RunPiecesSmokeTest(Func<string, string?> shot)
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
        PatternDocument Doc() => editor.Document;
        double Area(PieceEntity p) => Math.Abs(Polygon.SignedArea(Doc().PieceSewLine(p)));
        PieceEntity Named(string name) => Doc().Pieces.FirstOrDefault(p => p.Name == name) ?? throw new InvalidOperationException($"No hay ninguna pieza «{name}». {MessageText.Text}");
        void Show()
        {
            Surface.FitToDocument();
            Surface.View.OffsetPx += new Vec2(0, 50);
        }
        void Fresh()
        {
            editor.Reset(new PatternDocument());
            var rect = Construct.Rectangle(new Vec2(0, 0), 300, 200);
            Must(rect);
            Must(new CreatePieceCommand(rect.CreatedLineIds, "Delantero"));
            var draw = AddGeometryCommand.WithCorners([new(100, 0), new(100, 200), new(0, 120), new(300, 120)],
                [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)], []), (LineKind.Straight, [VertexRef.New(2), VertexRef.New(3)], [])], "x");
            Must(draw);
            var id = Doc().Pieces[0].Id;
            Must(new ApplyEditCommand("x", d =>
            {
                var b = new EditBatch();
                b.ReplacedPieces.Add(d.FindPiece(id)!.WithInternals([.. draw.CreatedLineIds.Select(l => new InternalLine(l, false))]));
                return b;
            }));
            Show();
        }

        var saved = Doc();
        SetValueMode(false);

        // Piezas por medidas: falda y cuello.
        editor.Reset(new PatternDocument());
        Execute("pieceSize");
        var size = tools["pieceSize"].Inputs!;
        (size.Values[0], size.Values[2], size.Values[3]) = ("0", "70", "60");
        size.Options[0] = true;
        tools["pieceSize"].Submit();
        Expect(Doc().Pieces.Count == 1 && Doc().Model.CutOf(Named("Falda").Id) is not null, "Falda de capa: no se creó o no entró en el modelo.");
        (size.Values[0], size.Values[4], size.Values[5], size.Values[6], size.Values[7]) = ("1", "7", "8", "11", "20");
        size.Options[0] = false;
        size.Options[2] = size.Options[3] = true;
        tools["pieceSize"].Submit();
        Expect(Named("Cuello").Notches.Count == 2, "Cuello: faltan los piquetes de los hombros.");
        size.Options[2] = size.Options[3] = false;
        for (var i = 1; i < 8; i++) size.Values[i] = "";
        size.Values[0] = "0";
        Show();
        Picture("piezas-por-medidas.png");

        // Extraer dos zonas y sacar una vista.
        Fresh();
        Execute("extractPiece");
        Click(50, 60);
        Surface.SimulateMove(S(200, 60));
        Picture("extraer.png");
        Click(200, 60);
        tools["extractPiece"].Finish();
        Expect(Math.Abs(Area(Named("Pieza extraída")) - 36000) < 1, "Extraer pieza: no salieron las dos zonas de abajo.");
        Execute("facing");
        Click(100, 60);
        Surface.SimulateMove(S(50, 60));
        Picture("vista.png");
        Click(50, 60);
        Expect(Math.Abs(Area(Named("Vista")) - 20000) < 1 && Math.Abs(Area(Named("Delantero")) - 60000) < 1, "Vista: no salió la parte del clic, o cambió la original.");
        Show();
        Picture("vista-y-extraida.png");

        // Cortar en horizontal, con nombres, y unir las dos por sus lados.
        Fresh();
        Execute("cutPiece");
        var cut = tools["cutPiece"].Inputs!;
        (cut.Values[0], cut.Values[1], cut.Values[2]) = ("3", "Canesú", "Bajo");
        Click(300, 80);
        (cut.Values[0], cut.Values[1], cut.Values[2]) = ("0", "", "");
        Expect(Math.Abs(Area(Named("Canesú")) - 36000) < 1 && Math.Abs(Area(Named("Bajo")) - 24000) < 1, "Cortar en horizontal: las partes no miden lo que toca.");
        Must(PieceMoves.Move(Doc(), Named("Canesú").Id, new Vec2(60, 90)));
        Show();
        Execute("joinPieces");
        var join = tools["joinPieces"].Inputs!;
        join.Options[1] = false;
        join.Values[0] = "Junta";
        Click(150, 170);
        Surface.SimulateMove(S(40, 80));
        Picture("unir.png");
        Click(40, 80);
        join.Options[1] = true;
        join.Values[0] = "";
        Expect(Doc().Pieces.Count == 1 && Math.Abs(Area(Named("Junta")) - 60000) < 1, "Unir piezas por sus lados: no quedó una entera.");

        // Unir casando dos sitios marcados (0.54): queda un escalón a cada lado.
        Fresh();
        Must(Construct.Rectangle(new Vec2(500, 40), 60, 80));
        Must(new CreatePieceCommand([.. Doc().Lines.TakeLast(4).Select(l => l.Id)], "Solapa", 10));
        Show();
        Execute("joinPieces");
        join.Options[3] = true;
        var side = Doc().Pieces[0].Edges.Select(e => Doc().FindLine(e.LineId)!).MaxBy(l => Doc().LinePolyline(l).Average(p => p.X))!;
        var middle = Polyline.AtDistance(Doc().LinePolyline(side), Doc().LineLength(side) / 2).Point;
        var whole = Area(Doc().Pieces[0]) + Area(Doc().Pieces[1]);
        Click(500, 80);
        Surface.SimulateMove(S(middle.X, middle.Y));
        Picture("unir-dos-sitios.png");
        Click(middle.X, middle.Y);
        join.Options[3] = false;
        Expect(Doc().Pieces is [var one] && Math.Abs(Area(one) - whole) < 1 && one.Edges.Count >= 7, $"Unir casando dos sitios: {MessageText.Text}");

        // Doblar casando dos puntos, sacándola entera, y encoger.
        Fresh();
        Execute("foldPiece");
        var fold = tools["foldPiece"].Inputs!;
        fold.Values[0] = "1";
        Click(0, 0);
        Click(300, 0);
        Surface.SimulateMove(S(50, 60));
        Picture("doblar.png");
        Click(50, 60);
        fold.Values[0] = "0";
        Expect(Math.Abs(Area(Named("Delantero")) - 30000) < 1, "Doblar pieza: no quedó la mitad.");
        editor.Undo.Undo();
        Execute("shrinkPiece");
        var shrink = tools["shrinkPiece"].Inputs!;
        (shrink.Values[0], shrink.Values[1]) = ("10 %", "2");
        Surface.SimulateMove(S(50, 60));
        Picture("encoger.png");
        Click(50, 60);
        (shrink.Values[0], shrink.Values[1]) = ("", "");
        Expect(Math.Abs(Area(Named("Delantero")) - 330 * 220) < 1, "Encoger o estirar: no mide lo que toca.");
        shrink.Options[0] = true;
        Click(50, 60);
        shrink.Options[0] = false;
        Expect(Math.Abs(Area(Named("Delantero")) - 60000) < 1, "Encoger o estirar: no volvió a su tamaño.");

        Execute("select");
        editor.Reset(saved);
    }
}

using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.35: colocar, girar, voltear sobre una línea, caminar con piquetes, posiciones y anclar.</summary>
public partial class MainWindow
{
    private void RunPlacingSmokeTest(Func<string, string?> shot)
    {
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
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
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(double x, double y)
        {
            Surface.Simulate(MouseButton.Left, true, S(x, y));
            Surface.Simulate(MouseButton.Left, false, S(x, y));
        }
        PatternDocument Doc() => editor.Document;
        PieceEntity Named(string name) => Doc().Pieces.First(p => p.Name == name);
        bool At(string name, double x, double y) => Doc().PieceSewLine(Named(name)).Any(p => p.DistanceTo(new Vec2(x, y)) < 0.05);
        void Fresh()
        {
            editor.Reset(new PatternDocument());
            foreach (var (name, x) in new[] { ("Delantero", 0.0), ("Espalda", 300.0) })
            {
                var rect = Construct.Rectangle(new Vec2(x, 0), 200, 300);
                Must(rect);
                Must(new CreatePieceCommand(rect.CreatedLineIds, name));
            }
            Surface.FitToDocument();
            // Sitio para que las piezas se muevan sin salirse.
            Surface.View.ZoomAt(Vec2.Zero, 0.6);
            Surface.View.OffsetPx = new Vec2(Surface.ActualWidth * 0.35, Surface.ActualHeight * 0.75);
        }

        var saved = Doc();
        SetValueMode(false);
        Fresh();

        // Mover: un punto suyo contra otro, y a unas coordenadas.
        Execute("movePiece");
        var move = tools["movePiece"].Inputs!;
        move.Values[2] = "1";
        Click(300, 0);
        Surface.SimulateMove(S(200, 0));
        Picture("mover-a-punto.png");
        Click(200, 0);
        Expect(At("Espalda", 200, 0) && At("Espalda", 400, 300), "Mover a un punto: la espalda no quedó contra el delantero.");
        move.Values[2] = "2";
        Click(400, 0);
        (move.Values[0], move.Values[1]) = ("52", "3");
        tools["movePiece"].Submit();
        Expect(At("Espalda", 520, 30), "Mover a la rejilla: el punto no quedó en las coordenadas escritas.");
        (move.Values[0], move.Values[1], move.Values[2]) = ("", "", "0");
        tools["movePiece"].Cancel();

        // Varias a la vez.
        Fresh();
        Execute("movePiece");
        move.Options[0] = true;
        Click(100, 60);
        Click(400, 60);
        tools["movePiece"].Finish();
        (move.Values[0], move.Values[1]) = ("5", "0");
        tools["movePiece"].Submit();
        move.Options[0] = false;
        (move.Values[0], move.Values[1]) = ("", "");
        Expect(At("Delantero", 50, 0) && At("Espalda", 350, 0), "Mover varias piezas: no se movieron las dos.");

        // Girar: paso fijo de 90° y alinear un punto.
        Fresh();
        Execute("rotatePiece");
        var rotate = tools["rotatePiece"].Inputs!;
        rotate.Values[2] = "4";
        Click(100, 60);
        rotate.Values[2] = "0";
        Expect(At("Delantero", -50, 50) && At("Delantero", 250, 250), "Girar a paso fijo: no giró 90° sobre su centro.");
        Fresh();
        Execute("rotatePiece");
        (rotate.Options[2], rotate.Values[3]) = (true, "1");
        Click(100, 60);
        Click(0, 0);
        Surface.SimulateMove(S(200, 300));
        Picture("girar-alinear.png");
        Click(200, 300);
        (rotate.Options[2], rotate.Values[3]) = (false, "0");
        Expect(At("Delantero", 360.56, 0), "Girar alineando: la esquina no quedó en horizontal con el punto de giro.");

        // Voltear sobre un lado, y volver a como estaba.
        Fresh();
        Execute("flipPiece");
        tools["flipPiece"].Inputs!.Options[2] = true;
        Click(0, 150);
        tools["flipPiece"].Inputs!.Options[2] = false;
        Expect(At("Delantero", -200, 0), "Voltear sobre una línea: no quedó al otro lado.");

        // Colocar y girar: el costado de la espalda sobre el del delantero, con ángulo.
        Fresh();
        Execute("placePiece");
        var place = tools["placePiece"].Inputs!;
        Click(300, 0);
        Click(300, 100);
        Click(200, 0);
        place.Values[0] = "-30";
        Surface.SimulateMove(S(200, 100));
        Picture("colocar-angulo.png");
        Click(200, 100);
        place.Values[0] = "";
        Expect(At("Espalda", 200, 0) && At("Espalda", 350, 259.81), "Colocar y girar: la espalda no quedó a 30° del costado.");

        // Posiciones: guardar, mover y volver; con una pieza anclada.
        Fresh();
        Execute("positions");
        var positions = tools["positions"].Inputs!;
        positions.Values[2] = "Montaje";
        tools["positions"].Submit();
        Must(PieceMoves.Move(Doc(), Named("Espalda").Id, new Vec2(80, 40)));
        positions.Values[0] = "0";
        UpdateLayout();
        Picture("posiciones.png");
        tools["positions"].Submit();
        positions.Values[0] = "1";
        Expect(Doc().Positions.Count == 1 && At("Espalda", 300, 0), "Posiciones: no volvió a donde estaba.");
        Execute("anchorPiece");
        Click(100, 60);
        Expect(Doc().IsAnchored(Named("Delantero").Id), "Anclar pieza: no quedó anclada.");
        Picture("anclada.png");
        Execute("movePiece");
        Click(100, 60);
        Click(150, 60);
        Expect(At("Delantero", 0, 0) && MessageText.Text.Contains("anclada", StringComparison.Ordinal), "Anclar pieza: se movió, o no lo dijo.");
        tools["movePiece"].Cancel();

        // Caminar: 12 cm escritos y piquete en las dos.
        Fresh();
        Execute("walk");
        var walk = tools["walk"].Inputs!;
        (walk.Values[0], walk.Values[3]) = ("12", "3");
        Click(200, 0);
        Click(300, 0);
        tools["walk"].Submit();
        Expect(Named("Delantero").Notches.Count == 1 && Named("Espalda").Notches.Count == 1, "Caminar: no puso el piquete en las dos.");
        walk.Options[1] = true;
        Picture("caminar-piquetes.png");
        walk.Options[1] = false;
        (walk.Values[0], walk.Values[3]) = ("", "0");
        tools["walk"].Cancel();

        Execute("select");
        editor.Reset(saved);
        Surface.FitToDocument();
        UpdateLayout();
    }
}

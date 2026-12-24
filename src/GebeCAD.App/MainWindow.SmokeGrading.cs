using System.Windows.Input;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.36: medir ángulos y entre líneas, reglas automáticas, copiar y girar reglas, tallas que se ven y medir por tallas.</summary>
public partial class MainWindow
{
    private void RunGradingSmokeTest(Func<string, string?> shot)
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
        PointEntity At(double x, double y) => Doc().Points.First(p => p.Position.DistanceTo(new Vec2(x, y)) < 0.05);
        Vec2 In(PointEntity p, int size) => Doc().GradedPosition(p, size);
        bool Is(Vec2 a, double x, double y) => a.DistanceTo(new Vec2(x, y)) < 0.05;
        ToolInputs Use(string tool, params (int Index, string Value)[] values)
        {
            Execute(tool);
            var inputs = tools[tool].Inputs!;
            for (var i = 0; i < inputs.Values.Length; i++) inputs.Values[i] = inputs.ItemsOf(i) is null ? "" : "0";
            foreach (var (i, value) in values) inputs.Values[i] = value;
            return inputs;
        }

        var saved = Doc();
        SetValueMode(false);
        editor.Reset(new PatternDocument());
        var ids = new List<int>();
        foreach (var (name, x) in new[] { ("Delantero", 0.0), ("Espalda", 300.0) })
        {
            var rect = Construct.Rectangle(new Vec2(x, 0), 200, 300);
            Must(rect);
            var piece = new CreatePieceCommand(rect.CreatedLineIds, name);
            Must(piece);
            ids.Add(piece.CreatedId);
        }
        // Una línea de dentro en el delantero, de (60, 150) al costado.
        var inner = AddGeometryCommand.WithCorners([new(60, 150), new(200, 150)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)], [])], "x");
        Must(inner);
        Must(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.FindPiece(ids[0])!.WithInternals([new InternalLine(inner.CreatedLineIds[0], false)]));
            return b;
        }));
        Surface.FitToDocument();
        Surface.View.ZoomAt(new Vec2(Surface.ActualWidth / 2, Surface.ActualHeight / 2), 0.8);
        var b0 = Doc().Sizes.BaseIndex;

        // Medir: ángulo de la esquina, y en vertical entre el bajo y la línea de dentro.
        Execute("measureAngle");
        Click(100, 0);
        Click(0, 100);
        Expect(MessageText.Text.Contains("90,0°", StringComparison.Ordinal), "Medir ángulo: no dio 90°.");
        Use("measureLines", (0, "1")).Options[0] = true;
        Click(100, 0);
        Click(100, 150);
        Surface.SimulateMove(S(130, 5));
        Picture("medir-vertical.png");
        Click(130, 0);
        Expect(MessageText.Text.Contains("15,00", StringComparison.Ordinal) && Doc().Dimensions.Count == 1, "Entre líneas en vertical: no midió 15 cm o no dejó la cota.");
        tools["measureLines"].Inputs!.Options[0] = false;
        tools["measureLines"].Inputs!.Values[0] = "0";
        Must(new ClearDimensionsCommand());

        // Por desplazamiento: la esquina de abajo a la derecha.
        Use("offsetGrade", (0, "0,5"), (1, "1"));
        Click(200, 0);
        Surface.SimulateMove(S(240, 60));
        Picture("escalar-desplazamiento.png");
        tools["offsetGrade"].Submit();
        Expect(Is(In(At(200, 0), b0 + 1), 210, -5), "Por desplazamiento: la esquina no fue a su sitio.");

        // Copiar solo X, y girar.
        Use("copyGrade", (0, "1"));
        Click(200, 0);
        Click(200, 300);
        Expect(Is(In(At(200, 300), b0 + 1), 210, 300), "Copiar solo X: no copió lo que toca.");
        Use("turnGrade", (0, "1"));
        Click(200, 0);
        Expect(Is(In(At(200, 0), b0 + 1), 210, 5), "Cambiar signo: no cambió.");
        editor.Undo.Undo();

        // Hasta el contorno.
        Use("contourGrade");
        Surface.SimulateMove(S(200, 150));
        Picture("escalar-contorno.png");
        Click(200, 150);
        Expect(Is(In(At(200, 150), b0 + 1), 210, 150), "Hasta el contorno: la línea de dentro no llega.");

        // Mover una talla (0.54): solo se mueve la que se coge.
        Use("moveSize");
        Click(210, -5);
        Surface.SimulateMove(S(216, -16));
        Picture("mover-una-talla.png");
        Click(216, -16);
        Expect(Is(In(At(200, 0), b0 + 1), 216, -16) && Is(In(At(200, 0), b0 + 2), 220, -10), $"Mover una talla: {In(At(200, 0), b0 + 1)} y {In(At(200, 0), b0 + 2)}.");
        editor.Undo.Undo();
        Use("moveSize", (0, $"{b0 + 2}"), (1, "0,3"));
        Click(200, 0);
        tools["moveSize"].Submit();
        Expect(Is(In(At(200, 0), b0 + 1), 213, -5), "Mover una talla con la medida escrita: no fue a su sitio.");
        editor.Undo.Undo();
        Use("moveSize");

        // Sacar una talla (0.54): sale al lado, con su forma y sin crecer.
        var pieces = Doc().Pieces.Count;
        Use("sizePiece", (0, $"{Doc().CutSizes.Count - 1}"));
        Click(100, 60);
        Surface.FitToDocument();
        Picture("sacar-talla.png");
        Expect(Doc().Pieces.Count == pieces + 1 && Doc().Pieces[^1].Name.EndsWith(Doc().CutSizes.Names[^1], StringComparison.Ordinal), "Sacar una talla: no salió la pieza.");
        editor.Undo.Undo();
        Surface.FitToDocument();

        // Otra línea de hilo, y un punto que escala con ella.
        Use("grain", (0, "1"));
        Click(40, 40);
        Click(40, 140);
        Expect(Doc().GradeLinesOf(Doc().FindPiece(ids[0])!) is [_], "Otra línea de hilo: no se puso.");
        Must(GradeLines.Use(Doc(), [At(200, 0).Id], Doc().GradeLinesOf(Doc().FindPiece(ids[0])!)[0].Id));
        Expect(Is(In(At(200, 0), b0 + 1), 205, 10), "Escalar con otro hilo: no crece hacia donde va la línea.");
        Execute("select");
        editor.SelectPoint(At(200, 0).Id);
        Picture("otro-hilo.png");
        editor.Undo.Undo();
        editor.Undo.Undo();
        Use("grain");

        // Mantener ángulo y paralela.
        Use("keepAngle");
        Click(0, 0);
        Expect(At(0, 0).Grade is not null, "Mantener ángulo: no puso regla.");
        editor.Undo.Undo();
        Use("parallelGrade", (0, "1"));
        Click(0, 0);
        Click(200, 0);
        Expect(Is(In(At(0, 0), b0 + 1), 0, -5), "Paralela en tallas: el bajo no quedó paralelo.");

        // Copiar de pieza a pieza.
        Use("copyGrade", (0, "3"));
        Click(0, 0);
        Click(300, 0);
        Expect(Is(In(At(500, 0), b0 + 1), 510, -5), "Copiar de pieza a pieza: faltan reglas.");
        editor.Undo.Undo();

        // Igualar largo: el bajo de la espalda crece lo mismo que el del delantero.
        Use("matchGrade");
        Click(480, 0);
        Surface.SimulateMove(S(100, 0));
        Picture("escalar-igualar.png");
        Click(100, 0);
        Expect(Is(In(At(500, 0), b0 + 1), 510, 0), "Igualar largo: no creció lo mismo.");

        // Distancia fija de un piquete, desde la punta que crece.
        Must(new AddNotchCommand(ids[1], Doc().FindPiece(ids[1])!.Edges[0].LineId, 80));
        Use("alongGrade");
        Click(380, 0);
        Click(500, 0);
        Expect(Math.Abs(Doc().ForSize(b0 + 1).FindPiece(ids[1])!.Notches[0].AlongMm - 90) < 0.05, "Distancia fija: el piquete no siguió a la punta.");

        // Punto escalado a la mitad del bajo.
        Use("addGradePoint");
        Click(440, 0);
        Expect(Is(In(At(440, 0), b0 + 1), 447, 0), "Punto escalado: no se repartió el crecimiento.");

        // Guardar las reglas de la pieza.
        Execute("saveRules");
        Click(100, 60);
        Expect(Doc().GradeRules.Count >= 2 && Doc().RuleNumberOf(At(200, 0).Id) is not null, "Guardar reglas: no se guardaron.");

        // Qué tallas se ven, y apiladas.
        Use("sizesView", (0, "2"), (1, "1"), (2, "4"));
        Expect(GradingToggle.IsChecked == true, "Qué tallas se ven: no se encendieron las tallas.");
        Click(200, 0);
        Surface.SimulateMove(S(250, 330));
        Picture("tallas-apiladas.png");
        Click(200, 0);
        Use("sizesView");
        GradingToggle.IsChecked = false;

        // Medir por tallas, comparando.
        var sizes = Use("measureSizes");
        sizes.Options[0] = true;
        Click(100, 0);
        tools["measureSizes"].Finish();
        Click(340, 0);
        Picture("medir-tallas-lineas.png");
        tools["measureSizes"].Finish();
        sizes.Options[0] = false;
        var table = OwnedWindows.OfType<LineSizesWindow>().FirstOrDefault() ?? throw new InvalidOperationException("Medir por tallas: no salió la tabla.");
        table.Close();
        var first = Doc().FindPiece(ids[0])!.Edges[0].LineId;
        var second = Doc().FindPiece(ids[1])!.Edges[0].LineId;
        if (shot("medir-tallas.png") is { } dialog)
            SaveDialogScreenshot(new LineSizesWindow(PieceMeasures.LinesBySize(Doc(), [first], [second]), Doc().Sizes.BaseName) { Owner = this }, dialog);

        Execute("select");
        editor.Reset(saved);
        Surface.FitToDocument();
        UpdateLayout();
    }
}

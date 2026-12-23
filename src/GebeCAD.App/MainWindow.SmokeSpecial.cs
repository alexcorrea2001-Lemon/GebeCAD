using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.45: puntos de un arreglo con el ratón, un largo para todas las tallas, un cliente, y las dos cosas en la marcada.</summary>
public partial class MainWindow
{
    private void RunSpecialSizesSmokeTest(Func<string, string?> shot)
    {
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"Largos y a medida: {what} {MessageText.Text}");
        }
        void Picture(string name)
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            MarkerArea.InvalidateVisual();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            UpdateLayout();
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(double x, double y)
        {
            Surface.Simulate(MouseButton.Left, true, S(x, y));
            Surface.Simulate(MouseButton.Left, false, S(x, y));
        }
        PatternDocument Doc() => editor.Document;

        var saved = Doc();
        SetValueMode(false);
        editor.Reset(new PatternDocument());
        // Dos piezas de pantalón, con la entrepierna en curva.
        foreach (var (name, x, way) in new[] { ("Delantero", 0.0, 1), ("Trasero", 700.0, -1) })
        {
            Vec2 V(double a, double b) => new(x + way * a, b);
            var draw = AddGeometryCommand.WithCorners([V(40, 0), V(260, 0), V(290, 420), V(300, 1000), V(60, 1000), V(50, 860), V(0, 760), V(20, 380)],
                [.. new[] { new[] { 0, 1 }, new[] { 1, 2, 3 }, new[] { 3, 4 }, new[] { 4, 5, 6 }, new[] { 6, 7, 0 } }.Select(l => (l.Length > 2 ? LineKind.Curve : LineKind.Straight, (IReadOnlyList<VertexRef>)l.Select(VertexRef.New).ToArray(), (IReadOnlyCollection<int>)Array.Empty<int>()))], name);
            Must(draw);
            Must(PieceEdits.CreateTrace(Doc(), draw.CreatedLineIds, [], null, 10, name));
            var id = Doc().Pieces[^1].Id;
            Must(new SetGrainCommand(id, V(150, 200), V(150, 800)));
            foreach (var i in new[] { 1, 2, 3 }) Must(new SetGradeCommand(draw.CreatedPointIds[i], [.. Enumerable.Repeat(new Vec2(way * 8, 0), Doc().Sizes.StepCount)]));
        }
        Surface.FitToDocument();
        Surface.View.ZoomAt(new Vec2(Surface.ActualWidth / 2, Surface.ActualHeight / 2), 0.8);

        // El arreglo: se escribe su nombre y se hace clic en los dos bajos; las rodillas, a la mitad.
        Execute("alterPoints");
        var tool = (AlterationTool)tools["alterPoints"];
        void Type(params string[] values) => values.CopyTo(tool.Inputs.Values, 0);
        Type("0", "Largo de pierna", "0", "-100", "8");
        Click(150, 0);
        Expect(Doc().Alterations is [{ Name: "Largo de pierna", Points.Count: 2 }], "el clic en el bajo no puso sus dos puntos.");
        Click(550, 0);
        Type("0", "", "0", "-50", "8");
        Click(290, 420);
        Click(410, 420);
        Click(20, 380);
        Click(680, 380);
        Expect(Doc().Alterations[0].Points.Count == 8, $"el arreglo tiene {Doc().Alterations[0].Points.Count} puntos y son 8.");
        Picture("arreglo-puntos.png");
        Click(20, 380);
        Expect(Doc().Alterations[0].Points.Count == 7, "otro clic no lo quitó.");
        editor.Undo.Undo();
        Type("1", "Cintura", "25", "0", "8");
        Click(300, 1000);
        Type("1", "", "-25", "0", "8");
        Click(400, 1000);
        Expect(Doc().Alterations.Count == 2 && Doc().Alterations[1].Points.Count == 2, "no se hizo el segundo arreglo.");

        // La ventana: corto y largo de todas las tallas, y un cliente con su medida.
        SpecialSizesWindow Open()
        {
            var window = NewSpecialSizesWindow();
            window.ShowActivated = false;
            window.Show();
            return window;
        }
        var made = Open();
        made.AddLength("C");
        made.ChangeBoxes[0].Text = "-5";
        made.AddLength("L");
        made.ChangeBoxes[0].Text = "nada";
        Expect(made.Says.Length > 0 && !made.Apply(), "deja guardar una medida que no es un número.");
        made.ChangeBoxes[0].Text = "5";
        Expect(made.Items.Count == 10 && made.Items.Where(x => x.Suffix == "L").All(x => x.Amounts.Values.First() == 50), "el largo no vale para toda la fila.");
        made.UpdateLayout();
        if (shot("largos.png") is { } light) SaveWindowImage(made, light);
        made.AddPerson();
        made.NameBox!.Text = "Ana Ruiz";
        made.Items[^1].Size = "42";
        made.ChangeBoxes[0].Text = "=81";
        Expect(!made.Apply() && made.Says.Contains("cuánto mide la talla 42"), "no explica que falta la medida de la talla. " + made.Says);
        made.OpenFix(0, ("38", "76"), ("40", "77"), ("42", "78"), ("44", "79"));
        made.UpdateLayout();
        if (shot("largos-arreglo.png") is { } fix) SaveWindowImage(made, fix);
        made.Choose("Ana Ruiz");
        made.MeasureBoxes[0].Text = "81";
        made.ChangeBoxes[1].Text = "4";
        Expect(made.ChangeBoxes[0].Text == "3", $"con lo que mide el cliente, cambia {made.ChangeBoxes[0].Text} y son 3.");
        made.UpdateLayout();
        if (shot("largos-cliente.png") is { } person) SaveWindowImage(made, person);
        Expect(made.Apply(), "no guardó. " + made.Says);
        made.Close();
        Expect(Doc().SpecialSizes.Count == 11 && Doc().SpecialSizes[^1] is { Name: "Ana Ruiz", Size: "42", Custom: true } ana && Math.Abs(ana.Amounts["Largo de pierna"] - 30) < 0.01, "las tallas no quedaron como se escribieron.");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        made = Open();
        made.Choose("Ana Ruiz");
        var version = Doc().Version;
        Expect(made.Apply() && Doc().Version == version, "guardar sin haber cambiado nada deja un paso en Deshacer.");
        made.UpdateLayout();
        if (shot("largos-oscuro.png") is { } dark) SaveWindowImage(made, dark);
        made.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        var empty = new SpecialSizesWindow(new PatternDocument(), _ => null, _ => { }) { Owner = this, ShowActivated = false };
        empty.Show();
        empty.UpdateLayout();
        if (shot("largos-vacia.png") is { } none) SaveWindowImage(empty, none);
        empty.Close();

        // En la marcada son tallas como las demás.
        var names = Doc().CutSizes.Names.ToList();
        var quantities = new int[names.Count];
        quantities[names.IndexOf("40")] = quantities[names.IndexOf("40 L")] = quantities[names.IndexOf("Ana Ruiz")] = 1;
        MarkerModeButton.IsChecked = true;
        Must(new SetMarkerCommand(Doc().Marker with { SizeQuantities = quantities, FabricWidthMm = 1500, PieceCopies = Doc().Pieces.ToDictionary(p => p.Id, _ => 2) }, "Tallas"));
        var placed = MarkerGeometry.PlaceAll(Doc(), Doc().Marker, new AutoPlacing(TimeSpan.FromSeconds(2)));
        Must(new SetMarkerCommand(placed.Marker, "Colocar"));
        Expect(placed.Marker.Placements.Count == 12 && MarkerGeometry.Issues(Doc(), Doc().Marker).Count == 0, "la marcada con tallas especiales no sale bien.");
        MarkerArea.FitToFabric();
        Picture("marcada-largos.png");
        PatternModeButton.IsChecked = true;
        Execute("select");
        editor.Reset(saved);
    }
}

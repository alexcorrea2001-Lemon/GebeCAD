using System.Windows.Threading;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>0.52: variantes de la prenda, la orden con colores repartida en marcadas, cambiarla a mano y telas guardadas.</summary>
    private void RunOrderSmokeTest(Func<string, string?> shot)
    {
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Orden: " + what);
        }
        void Settle()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            UpdateLayout();
        }
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) Expect(false, error);
        }
        void Capture(System.Windows.Window window, string name)
        {
            window.UpdateLayout();
            Settle();
            window.UpdateLayout();
            if (shot(name) is { } path) SaveWindowImage(window, path);
        }
        // Como se ve en una pantalla más grande que la de las pruebas.
        void CaptureAt(System.Windows.Window window, double width, double height, string name)
        {
            if (shot(name) is not { } path) return;
            var content = (System.Windows.UIElement)window.Content;
            window.Content = null;
            var holder = new System.Windows.Controls.Border { Child = content, Background = window.Background, Width = width, Height = height };
            System.Windows.Documents.TextElement.SetFontFamily(holder, window.FontFamily);
            System.Windows.Documents.TextElement.SetFontSize(holder, window.FontSize);
            System.Windows.Documents.TextElement.SetForeground(holder, window.Foreground);
            for (var i = 0; i < 3; i++)
            {
                holder.Measure(new System.Windows.Size(width, height));
                holder.Arrange(new System.Windows.Rect(0, 0, width, height));
                holder.UpdateLayout();
                Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            }
            SaveElementImage(holder, path);
            holder.Child = null;
            window.Content = content;
            window.UpdateLayout();
        }
        PatternDocument Doc() => editor.Document;

        var (saved, savedFabrics) = (Doc(), settings.Fabrics);
        settings.Fabrics = [];
        editor.Reset(ReviewPattern());
        PatternModeButton.IsChecked = true;
        int Sleeve(string name, double x, double length)
        {
            Vec2[] p = [new(0, 0), new(0, 300), new(length * 0.72, 330), new(length * 0.86, 290), new(length, 165), new(length * 0.86, 40), new(length * 0.72, 0)];
            var draw = AddGeometryCommand.WithCorners([.. p.Select(q => q + new Vec2(x, 700))],
                [.. new[] { new[] { 0, 1 }, [1, 2], [2, 3, 4, 5, 6], [6, 0] }.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, (IReadOnlyList<VertexRef>)[.. l.Select(VertexRef.New)], (IReadOnlyCollection<int>)Array.Empty<int>()))], "Manga");
            Must(draw);
            Must(PieceEdits.CreateTrace(Doc(), draw.CreatedLineIds, [], null, 10, name));
            var id = Doc().Pieces[^1].Id;
            Must(new SetGrainCommand(id, new Vec2(x + 20, 850), new Vec2(x + length * 0.6, 850)));
            return id;
        }
        var (longSleeve, shortSleeve) = (Sleeve("Manga larga", 0, 560), Sleeve("Manga corta", 700, 250));
        var rect = Construct.Rectangle(new Vec2(1050, 700), 380, 90);
        Must(rect);
        Must(PieceEdits.CreateTrace(Doc(), rect.CreatedLineIds, [], null, 10, "Cuello"));
        var collar = Doc().Pieces[^1].Id;
        var ids = Doc().Pieces.ToDictionary(p => p.Name, p => p.Id);
        Must(new SetModelCommand(new GarmentModel("Blusa", "", [new Fabric("Principal", 1500, 9), new Fabric("Forro", 1400, 3)], new Dictionary<int, PieceCut>
        {
            [ids["Delantero"]] = new("Principal", 2, true, null), [ids["Espalda"]] = new("Principal", 2, true, null), [longSleeve] = new("Principal", 2, true, null), [shortSleeve] = new("Principal", 2, true, null),
            [collar] = new("Principal", 2, false, null),
        }, [])));

        // Dos variantes: manga larga, y manga corta con el cuello de la otra tela.
        var variants = NewVariantsWindow();
        variants.ShowActivated = false;
        variants.Show();
        variants.Call(0, "Manga larga");
        variants.Set(0, shortSleeve, on: false);
        variants.AddColumn(" ");
        Expect(!variants.Save() && variants.Says.Contains("nombre", StringComparison.Ordinal), "deja guardar una variante sin nombre.");
        variants.Call(1, "Manga corta");
        variants.Set(1, shortSleeve, on: true);
        variants.Set(1, longSleeve, on: false);
        variants.Set(1, collar, on: true, new PieceCut("Forro", 2, false, null));
        Capture(variants, "variantes.png");
        Expect(variants.Save() && Doc().Model.Variants.Count == 2, "no guardó las variantes. " + variants.Says);
        variants.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        variants = NewVariantsWindow();
        variants.ShowActivated = false;
        variants.Show();
        Capture(variants, "variantes-oscuro.png");
        variants.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);

        // La orden: dos variantes, dos colores, y se reparte mientras se escribe.
        var corta = MarkerBook.LineOfVariant(1);
        var window = NewOrderWindow();
        window.ShowActivated = false;
        window.Show();
        window.NumberBox.Text = "2417";
        window.AddColor("Azul marino");
        window.AddColor("Blanco");
        window.Type(0, 0, "38", "20");
        window.Type(0, 0, "40", "40");
        window.Type(0, 0, "42", "20");
        window.Type(0, 1, "38", "10");
        window.Type(0, 1, "40", "20");
        window.Type(0, 1, "42", "10");
        window.Type(corta, 0, "38", "15");
        window.Type(corta, 0, "40", "15");
        window.Limits("150", "30", "6", "");
        var plan = window.PlanOf("Principal")!;
        Expect(plan is { Missing: 0, Extra: 0, Garments: 150 } && plan.Markers.Count is 2 or 3, $"reparte mal: {plan.Garments} prendas en {plan.Markers.Count} marcadas, faltan {plan.Missing} y sobran {plan.Extra}.");
        Expect(window.Covered.StartsWith("Sale justo", StringComparison.Ordinal) && window.CanMake, "no dice que sale justo. " + window.Covered + window.Says);
        Expect(window.PlanOf("Forro") is { Garments: 30 }, "el cuello de la corta no va a la marcada de Forro.");
        Capture(window, "orden.png");
        window.ToEnd();
        Capture(window, "orden-abajo.png");
        CaptureAt(window, 1164, 842, "orden-grande.png");
        window.Type(0, 0, "40", "cuatro");
        Expect(!window.CanMake && window.Says.Contains("número entero", StringComparison.Ordinal), "deja pasar una cantidad que no es un número.");
        window.Type(0, 0, "40", "40");
        // A mano: una prenda más en la primera, y se ve lo que sobra. Después, solas otra vez.
        window.TypeGarments(0, 0, "3");
        Expect(window.Covered.Contains("Sobra", StringComparison.Ordinal) && window.PlanOf("Principal")!.Extra > 0, "al cambiar una marcada a mano no dice lo que sobra. " + window.Covered);
        Capture(window, "orden-mano.png");
        window.ShareAgain();
        Expect(window.PlanOf("Principal")!.Extra == 0, "no vuelve a repartir.");
        Expect(window.MakeMarkers() && Doc().MarkersOf("Principal").Count == plan.Markers.Count && !window.CanMake, "no hizo las marcadas. " + window.Says);
        Expect(Doc().Order is { Number: "2417" } && Doc().MarkersOf("Principal").Sum(m => m.Repeats * m.SizeQuantities.Sum()) == 120, "las marcadas no llevan las prendas de la orden.");
        window.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        window = NewOrderWindow();
        window.ShowActivated = false;
        window.Show();
        Expect(!window.CanMake, "al abrirla otra vez dice que hay que poner las marcadas al día.");
        window.See("Forro");
        Capture(window, "orden-oscuro.png");
        window.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);

        // En Marcada, cada una por separado.
        MarkerModeButton.IsChecked = true;
        ShowMarkerOf(new MarkerKey("Principal", 1));
        Settle();
        Expect(markerBar.Fabrics.Count == Doc().MarkerKeys.Count && markerBar.Fabrics[0] == "Principal 1", "la barra no enseña las marcadas de la orden: " + string.Join(", ", markerBar.Fabrics));
        Execute("mkAllDown");
        MarkerArea.FitToFabric();
        Settle();
        toast.Hide();
        Settle();
        Expect(MarkerGeometry.Unplaced(Doc(), Doc().Marker).Count == 0 && MarkerGeometry.Issues(Doc(), Doc().Marker).Count == 0, "las piezas de la primera marcada no se bajan bien.");
        if (shot("marcada-orden.png") is { } mk) SaveScreenshot(mk);

        // Una tela guardada: se pone con su nombre y se usa en otra.
        var cloth = NewFabricWindow();
        cloth.ShowActivated = false;
        cloth.Show();
        cloth.Remember();
        Expect(cloth.Says.Contains("qué tela es", StringComparison.Ordinal), "deja guardar una tela sin nombre.");
        cloth.Use(FabricSpread.Open, Bundling.AlternateGarments, "", "");
        cloth.Shrink("3", "");
        cloth.CallIt("Popelín");
        cloth.Remember();
        Expect(settings.Fabrics is [{ Name: "Popelín", Settings.ShrinkLengthPct: 3 }], "no guardó la tela. " + cloth.Says);
        Capture(cloth, "tela-guardada.png");
        Expect(cloth.Apply() && Doc().MarkersOf("Principal").All(m => m.Options is { ShrinkLengthPct: 3, Category: "Popelín" }), "la tela no quedó en todas las marcadas de Principal. " + cloth.Says);
        cloth.Close();
        ShowMarkerOf("Forro");
        cloth = NewFabricWindow();
        cloth.Pick("Popelín");
        Expect(cloth.Apply() && Doc().Marker.Options is { ShrinkLengthPct: 3, Bundling: Bundling.AlternateGarments }, "elegir una tela guardada no pone lo suyo. " + cloth.Says);

        // «Otros modelos» y el costo, con variantes.
        ShowMarkerOf(new MarkerKey("Principal", 2));
        var models = NewModelsWindow();
        models.ShowActivated = false;
        models.Show();
        models.Pick(corta);
        Expect(models.Listed == 2 && models.OnCloth(corta) > 0, "«Otros modelos» no enseña las variantes.");
        Capture(models, "modelos-variantes.png");
        models.Close();
        var costs = NewCostWindow();
        costs.ShowActivated = false;
        costs.Show();
        Capture(costs, "costo-variantes.png");
        costs.Close();

        var html = OrderSheet.Html(Doc(), Doc().Order!, DateTime.Now);
        Expect(html.Contains("Orden 2417", StringComparison.Ordinal) && html.Contains("Azul marino", StringComparison.Ordinal) && html.Contains("Marcadas de Forro", StringComparison.Ordinal), "a la hoja de la orden le falta algo.");
        PatternModeButton.IsChecked = true;
        settings.Fabrics = savedFabrics;
        Execute("select");
        editor.Reset(saved);
        Settle();
    }
}

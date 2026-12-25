using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Tests.Digitizing;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.50: abrir una foto (girada, como la guarda un móvil), sacar sus piezas a su tamaño y dejarla debajo.</summary>
public partial class MainWindow
{
    private void RunPhotoSmokeTest(Func<string, string?> shot)
    {
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"Digitalizar foto: {what} {MessageText.Text}");
        }
        void Settle()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        }
        void Picture(Window window, string name)
        {
            window.UpdateLayout();
            Settle();
            if (shot(name) is { } path) SaveWindowImage(window, path);
        }
        DigitizeWindow Shown(DigitizeWindow window)
        {
            window.ShowActivated = false;
            window.Show();
            return window;
        }
        PatternDocument Doc() => editor.Document;

        var folder = Path.Combine(Path.GetTempPath(), "gebecad-humo", "fotos");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);

        // Como la guarda un móvil puesto de pie: girada, y con el giro y la focal apuntados.
        string Save(string name, PhotoSample sample)
        {
            var source = BitmapSource.Create(sample.Width, sample.Height, 96, 96, PixelFormats.Bgr24, null, sample.Render(), sample.Width * 3);
            var turned = new TransformedBitmap(source, new RotateTransform(270));
            var data = new BitmapMetadata("jpg");
            data.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
            data.SetQuery("/app1/ifd/exif/{ushort=41989}", (ushort)28);
            var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
            encoder.Frames.Add(BitmapFrame.Create(turned, null, data, null));
            var path = Path.Combine(folder, name);
            using var file = File.Create(path);
            encoder.Save(file);
            return path;
        }
        PhotoSample Scene((Vec2[], (Vec2, Vec2)[]) piece, Vec2 at, double degrees, Vec2 sheet, double tilt, double roll)
        {
            var placed = PhotoSample.Placed(piece, at, degrees);
            return new PhotoSample { Width = 2000, Height = 1500, Focal = 1290 * 1.25, TiltX = tilt, TiltY = 0.6 - tilt, Roll = roll, HeightMm = 820, Over = new Vec2(20, 0), Glare = (new Vec2(-142, 5), 38, 75) }.With(placed.Outline, placed.Pencil).WithSheet(sheet, 3);
        }

        var saved = Doc();
        editor.Reset(new PatternDocument());

        var window = Shown(NewDigitizeWindow());
        Picture(window, "digitalizar-inicio.png");

        // Una foto: la pieza sale con sus lados y su margen.
        var facing = PhotoFile.Open(Save("Vista.jpg", Scene(PhotoSample.Facing(), new Vec2(-120, -70), 0, new Vec2(-275, 0), 5, 2)));
        Expect(facing is { Width: 2000, Height: 1500, Camera: not null, Dpi: null }, $"la foto se ha abierto mal ({facing.Width} × {facing.Height}, cámara {facing.Camera}).");
        window.Use(facing);
        Expect(window.Session is { Problem: null, Pieces.Count: 1 } && window.Session.Pieces[0].Sides.Count(s => s.IsStraight) == 7, $"no ha salido la pieza: {window.Session!.Problem} {(window.Session.Pieces.Count > 0 ? window.Session.Pieces[0].Sides.Count : 0)} lados.");
        var long_ = window.Session.Pieces[0].Sides.Max(s => s.LengthMm);
        Expect(Math.Abs(long_ - 460.2) < 4, $"el lado largo sale a {long_:0.0} mm y mide 460,2.");
        Picture(window, "digitalizar-foto.png");

        // Medida real con la cinta, margen y flecha del hilo.
        window.BoxOf("real")!.Text = Units.Format(460);
        Expect(window.Press("realApply") && window.Says.Length == 0 && Math.Abs(window.Session.Pieces[0].Sides.Max(s => s.LengthMm) - 460) < 0.01, "no se ajusta a la medida real. " + window.Says);
        window.BoxOf("real")!.Text = Units.Format(600);
        window.Press("realApply");
        Expect(window.Says.Contains("Se separa mucho"), "aceptó una medida imposible.");
        window.BoxOf("margin")!.Text = Units.Format(15);
        window.Press("marginApply");
        Expect(window.Session.Pieces[0].Margins.Count(m => Math.Abs(m - 15) < 0.01) == 1, "el margen del lado no cambia.");
        var piece = window.Session.Pieces[0];
        var middle = Polygon.Centroid([.. piece.Sides.SelectMany(s => s.Points.Skip(1))]);
        window.Press("grain");
        window.Canvas.Press(window.Canvas.OnScreen(middle + new Vec2(120, 0)));
        window.Canvas.Press(window.Canvas.OnScreen(middle - new Vec2(160, 0)));
        Expect(piece.Grain is { } g && g.End.X < g.Start.X, "la flecha del hilo no se marca.");
        window.BoxOf("name0")!.Text = "Vista delantero";
        Picture(window, "digitalizar-lado.png");
        window.ScrollDown();
        window.ShowPhoto(false);
        Picture(window, "digitalizar-lado-abajo.png");
        window.Accept();
        AfterDigitizing(window);
        Expect(Doc().Pieces is [{ Name: "Vista delantero", Edges.Count: 7 } made] && Math.Abs(made.GrainEnd.Y - made.GrainStart.Y) < 1e-6 && made.GrainEnd.X > made.GrainStart.X, "la pieza no ha entrado como era.");
        Expect(IsChecked("showPhoto"), "la foto no se ha quedado debajo.");
        var cut = Doc().PieceCutLine(Doc().Pieces[0]);
        Expect(Math.Abs(cut.Max(p => p.X) - cut.Min(p => p.X) - 526) < 6, "no está a su tamaño.");
        Settle();
        if (shot("digitalizada.png") is { } full) SaveScreenshot(full);

        // Dos fotos de una pieza con curvas, en oscuro.
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        window = Shown(NewDigitizeWindow());
        window.Use(PhotoFile.Open(Save("Delantero 1.jpg", Scene(PhotoSample.Front(), new Vec2(-110, -230), 0, new Vec2(-275, 0), 4, 0))),
            PhotoFile.Open(Save("Delantero 2.jpg", Scene(PhotoSample.Front(), new Vec2(-60, 230), -90, new Vec2(-240, -20), -4, 3))));
        Expect(window.Session is { UsesBoth: true, Pieces.Count: 1 } && window.Session.Pieces[0].Sides.Count(s => !s.IsStraight) == 2, "no casa las dos fotos: " + window.Session!.Problem);
        var made2 = window.Session!.Pieces[0].Preview;
        Expect(window.Session!.Drift is not null && made2 is not null && made2.Sides.All(s => s.Points.Count <= 4) && made2.PointCount <= 10, $"salen demasiados puntos: {made2?.PointCount}.");
        window.ChooseSide(0, Enumerable.Range(0, 6).First(i => !window.Session!.Pieces[0].Sides[i].IsStraight));
        window.Session!.Pieces[0].FoldSide = Enumerable.Range(0, 6).MaxBy(i => window.Session.Pieces[0].Sides[i].LengthMm);
        Picture(window, "digitalizar-dos-oscuro.png");
        window.Accept();
        AfterDigitizing(window);
        Expect(Doc().Pieces.Count == 2 && Doc().IsMirrored(Doc().Pieces[1]), "la media pieza no ha entrado simétrica.");
        Settle();
        if (shot("digitalizadas-oscuro.png") is { } dark) SaveScreenshot(dark);
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        Execute("showPhoto");
        Expect(!IsChecked("showPhoto"), "la foto no se esconde.");
        editor.Undo.Undo();
        Expect(Doc().Pieces.Count == 1, "deshacer no quita la pieza.");

        // Dos piezas en la misma foto, y una no se quiere.
        var (one, two) = (PhotoSample.Placed(PhotoSample.Facing(), new Vec2(-230, -250)), PhotoSample.Placed(PhotoSample.Facing(), new Vec2(-230, 80)));
        window = Shown(NewDigitizeWindow());
        window.Use(PhotoFile.Open(Save("Vistas.jpg", new PhotoSample { Width = 2000, Height = 1500, Focal = 1290 * 1.25, HeightMm = 840, Over = new Vec2(-60, 0) }.With(one.Outline, one.Pencil).With(two.Outline, two.Pencil).WithSheet(new Vec2(-370, 0), 2))));
        Expect(window.Session is { Problem: null, Pieces.Count: 2 }, "no salen las dos piezas: " + window.Session!.Problem);
        window.Session!.Pieces[1].Included = false;
        window.ChooseSide(0, 0);
        Picture(window, "digitalizar-varias.png");
        Expect(window.Press("sheet"), "no se pueden marcar las esquinas del folio.");
        Picture(window, "digitalizar-marcar.png");
        window.Close();
        AfterDigitizing(window);
        Expect(Doc().Pieces.Count == 1, "cerrar sin crear no tiene que hacer nada.");

        // 1.1.0: un patrón usado, con dobleces, celo, una esquina rota, piquetes cortados y uno a lápiz. Sale entero y se retoca a mano.
        var used = PhotoSample.Placed(PhotoSample.Front(), new Vec2(-20, -230));
        Vec2 On(double x, double y) => new(x - 20, y - 230);
        window = Shown(NewDigitizeWindow());
        window.Use(PhotoFile.Open(Save("Usado.jpg", new PhotoSample { Width = 2000, Height = 1500, Focal = 1290 * 1.25, TiltX = 4, TiltY = -3, HeightMm = 900, Over = new Vec2(-20, 0), Cloth = true, TableEdge = (-500, -470) }
            .With(new PhotoSample.Paper(used.Outline, [.. used.Pencil, (On(1, 210), On(6, 210)), (On(6, 206), On(6, 214))])
            {
                Creases = [(On(0, 383), On(262, 383), 0.24, 34), (On(0, 170), On(262, 170), 0.2, 26)], Dents = [(On(250, 0), 0.34, 26), (On(262, 260), 0.3, 20)],
                Tapes = [(On(-5, 40), On(16, 95))], Cuts = [(On(16, -1), On(16, 6)), (On(130, -1), On(130, 5)), (On(256, 130), On(249.5, 130.3))],
            }).WithSheet(new Vec2(-270, 0), 3))));
        Expect(window.Session is { Problem: null, Pieces.Count: 1 }, "no sale el patrón usado: " + window.Session!.Problem);
        var old = window.Session!.Pieces[0];
        Expect(old.Sides.Count == 6 && old.Notches.Count == 3 && old.Preview is { Refused.Count: 0 }, $"el patrón usado sale mal: {old.Sides.Count} lados y {old.Notches.Count} piquetes.");
        Picture(window, "digitalizar-usado.png");
        Expect(!window.CoversPiece(), "la barra de arreglar a mano tapa la pieza.");
        var grips = old.Notches.Count;
        if (old.Marks.Count > 0) Expect(window.Press("marks") && old.Marks.Count == 0 && old.Notches.Count > grips && window.Press("undo") && old.Notches.Count == grips, "las rayitas no se ponen o no se deshacen.");
        var curved = Enumerable.Range(0, 6).First(i => old.PointsOf(i).Count > 2);
        foreach (var point in new[] { 0, 1 })
        {
            var (was, start) = (old.PointsOf(curved)[point], window.Canvas.OnScreen(old.PointsOf(curved)[point]));
            window.Canvas.Press(start);
            window.Canvas.Carry(start + new Vector(14, 9));
            if (point == 0) Picture(window, "digitalizar-arrastrar.png");
            window.Canvas.LetGo();
            Expect(window.Says.Length == 0 && old.PointsOf(curved)[point].DistanceTo(was) > 2, "el punto no se mueve al arrastrarlo. " + window.Says);
            var moved = old.PointsOf(curved)[point];
            Expect(window.Shortcut(System.Windows.Input.Key.Right, System.Windows.Input.ModifierKeys.None) && Math.Abs(old.PointsOf(curved)[point].X - moved.X - 1) < 1e-6, "las flechas no mueven el punto.");
            Expect(window.Shortcut(System.Windows.Input.Key.Z, System.Windows.Input.ModifierKeys.Control) && window.Shortcut(System.Windows.Input.Key.Z, System.Windows.Input.ModifierKeys.Control) && old.PointsOf(curved)[point].NearlyEquals(was), "deshacer no devuelve el punto a su sitio.");
        }
        var straightSide = Enumerable.Range(0, 6).MaxBy(i => old.Sides[i].IsStraight ? old.Sides[i].LengthMm : 0);
        Expect(window.Press("bridge"), "no está «Enderezar trozo».");
        Picture(window, "digitalizar-enderezar.png");
        foreach (var part in new[] { 0.3, 0.6 }) window.Canvas.Press(window.Canvas.OnScreen(old.Sides[straightSide].Points[0] + ((old.Sides[straightSide].Points[^1] - old.Sides[straightSide].Points[0]) * part)));
        Expect(window.Says.Length == 0 && old.Sides.Count == 6 && window.Session.CanUndo, "enderezar un trozo falla. " + window.Says);
        // Un margen imposible no bloquea la pieza: lo dice y marca el lado.
        window.ChooseSide(0, straightSide);
        window.BoxOf("margin")!.Text = Units.Format(150);
        window.Press("marginAll");
        Expect(old.Preview is { Refused.Count: > 0 }, "un margen imposible no se avisa.");
        Picture(window, "digitalizar-sin-margen.png");
        window.Press("undo");
        window.Accept();
        AfterDigitizing(window);
        Expect(Doc().Pieces.Count == 2 && Doc().Pieces[1].Notches.Count == 3, "el patrón usado no entra con sus piquetes.");
        editor.Undo.Undo();

        // Sin folio lo dice, y se puede dar una medida.
        var placed = PhotoSample.Placed(PhotoSample.Facing(), new Vec2(-200, -70));
        window = Shown(NewDigitizeWindow());
        window.Use(PhotoFile.Open(Save("Sin folio.jpg", new PhotoSample { HeightMm = 800, Over = new Vec2(60, 20) }.With(placed.Outline, placed.Pencil))));
        Expect(window.Says.Contains("folio"), "no dice que falta el folio.");
        Picture(window, "digitalizar-sin-folio.png");
        window.Close();
        AfterDigitizing(window);
        Expect(Doc().Pieces.Count == 1, "cerrar sin crear no tiene que hacer nada.");

        editor.Reset(saved);
        Surface.FitToDocument();
        Expect(!Surface.HasBackdrops, "la foto sigue al abrir otro patrón.");
    }
}

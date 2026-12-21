using System.Windows;
using System.Windows.Media;
using ICommand = GebeCAD.Core.Commands.ICommand;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>
    /// 0.25 Rediseño y modo oscuro: barra izquierda con secciones, ficha de la pieza con iconos, y la misma ventana en
    /// claro y en oscuro (capturas «rediseno-claro.png» y «rediseno-oscuro.png»). Trabaja en un documento nuevo.
    /// </summary>
    private void RunThemeSmokeTest(Func<string, string?> shot)
    {
        void Fail(string what) => throw new InvalidOperationException(what);
        void Must(ICommand c)
        {
            if (editor.TryExecute(c) is { } error) Fail(error);
        }

        if (!quickBar.SectionTitles.SequenceEqual(["BÁSICO", "GEOMETRÍA", "PATRONAJE"]))
            Fail($"Barra izquierda: secciones {string.Join(", ", quickBar.SectionTitles)}.");

        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        Must(Construct.Rectangle(new Vec2(0, 0), 396, 425));
        var create = new CreatePieceCommand(editor.Document.Lines.Select(l => l.Id).ToArray(), "Pieza 2");
        Must(create);
        var id = create.CreatedId;
        var bottom = editor.Document.Lines.Single(l => editor.Document.LinePolyline(l).All(p => Math.Abs(p.Y) < 1e-9)).Id;
        Must(Darts.Create(editor.Document, id, bottom, new Vec2(110, 0), new Vec2(110, 100), 30, 165, 0, DartPress.TowardA, true, DartAxis.Square)); // 0.27: hilo horizontal, eje perpendicular al borde
        Must(Darts.Cap(editor.Document, id, 0));
        editor.SelectPiece(id);
        Execute("point");
        Surface.FitToDocument();
        UpdateLayout();
        if (PieceInfoRows.Children.Count < 6) Fail("Ficha técnica: faltan renglones.");
        if (shot("rediseno-claro.png") is { } light) SaveScreenshot(light);

        Chrome.ThemeManager.Apply(AppTheme.Dark);
        UpdateLayout();
        if (Chrome.ThemeManager.FrozenKeys.Count > 0)
            Fail($"Modo oscuro: pinceles congelados ({string.Join(", ", Chrome.ThemeManager.FrozenKeys)}).");
        if (((SolidColorBrush)guide.Background).Color != ((SolidColorBrush)FindResource("GuideBackBrush")).Color) Fail("Modo oscuro: la ayuda flotante sigue clara.");
        if (((SolidColorBrush)ribbon.Body.Background).Color != ((SolidColorBrush)FindResource("ChromeBackBrush")).Color) Fail("Modo oscuro: la cinta sigue clara.");
        var card = ((SolidColorBrush)FindResource("CardBrush")).Color;
        if (card.R + card.G + card.B > 3 * 80) Fail($"Modo oscuro: las tarjetas siguen claras ({card}).");
        if (Application.Current.ThemeMode != ThemeMode.Dark) Fail("Modo oscuro: los controles de Windows siguen en claro.");
        if (((SolidColorBrush)RailBorder.Background).Color != ((SolidColorBrush)FindResource("RailBackBrush")).Color) Fail("Modo oscuro: la barra izquierda no cambió.");
        if (shot("rediseno-oscuro.png") is { } dark) SaveScreenshot(dark);

        // 0.26 nota 2: el oscuro es gris neutro (sin el tono azul marino).
        if (Math.Max(card.R, Math.Max(card.G, card.B)) - Math.Min(card.R, Math.Min(card.G, card.B)) > 6) Fail($"Modo oscuro: las tarjetas tienen tono ({card}).");

        // 0.26 nota 9: el color de acento cambia la herramienta elegida y los botones principales.
        Chrome.ThemeManager.Apply(AppTheme.Light, "Verde");
        UpdateLayout();
        var green = Chrome.ThemeManager.ToColor(ThemePalette.Ui(false, "Verde")["AccentBrush"]);
        if (((SolidColorBrush)FindResource("AccentBrush")).Color != green) Fail("Acento: la app no tomó el verde.");
        if (((SolidColorBrush)DialogParts.Res("AccentBrush")).Color != green) Fail("Acento: los pinceles del código no tomaron el verde.");
        if (((SolidColorBrush)FindResource("AccentButtonBackground")).Color != green) Fail("Acento: los controles de Windows («Aplicar», casillas) siguen con el azul de Windows.");
        if (shot("acento-verde.png") is { } accentShot) SaveScreenshot(accentShot);
        SaveDialogScreenshot(new SettingsWindow(settings) { Owner = this }, shot("ajustes-verde.png"));
        Chrome.ThemeManager.Apply(AppTheme.Dark, "Naranja");
        UpdateLayout();
        if (shot("acento-naranja-oscuro.png") is { } accentDark) SaveScreenshot(accentDark);

        Chrome.ThemeManager.Apply(AppTheme.Light, ThemePalette.DefaultAccent);
        UpdateLayout();
        card = ((SolidColorBrush)FindResource("CardBrush")).Color;
        if (card != Colors.White) Fail($"Modo claro: las tarjetas no volvieron a blanco ({card}).");
        Execute("select");
        editor.Reset(saved);
    }
}

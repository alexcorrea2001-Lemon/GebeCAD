using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;

namespace GebeCAD.App;

/// <summary>
/// 0.52.1: que la ventana responda. De todas las herramientas se sale (Esc, menú del botón derecho, su propio botón) y el dibujo sigue
/// al ratón sin parones.
/// </summary>
public partial class MainWindow
{
    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);

    private void RunResponseSmokeTest()
    {
        var saved = editor.Document;
        SetValueMode(false);
        var wrong = new List<string>();
        CheckExits(wrong);
        CheckQuickHand(wrong);
        CheckNothingIsTyped(wrong);
        CheckStalls(wrong);
        SetValueMode(false);
        editor.Reset(saved);
        Surface.FitToDocument();
        Execute("select");
        if (wrong.Count > 0) throw new InvalidOperationException($"No responde: {string.Join("; ", wrong)}");
    }

    /// <summary>Una tecla, como si se pulsara: donde esté el foco y desde la ventana hacia dentro.</summary>
    private void PressKey(Key key)
    {
        var target = Keyboard.FocusedElement as UIElement ?? Surface;
        foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this)!, Environment.TickCount, key) { RoutedEvent = routed };
            target.RaiseEvent(e);
            if (e.Handled) return;
        }
    }

    private void CheckExits(List<string> wrong)
    {
        var start = GbcSerializer.Serialize(ReviewPattern());
        var stuck = new Dictionary<string, List<string>>();
        void Click(double x, double y)
        {
            var at = Surface.View.WorldToScreen(new Vec2(x, y));
            Surface.SimulateMove(at);
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }
        foreach (var id in tools.Keys.Where(k => k != "select"))
        {
            void Try(string how, Action leave)
            {
                editor.Reset(GbcSerializer.Deserialize(start));
                Surface.FitToDocument();
                Execute("select");
                Execute(id);
                if (currentTool != id) throw new InvalidOperationException($"No se ha podido elegir «{id}».");
                var said = resultsShown;
                leave();
                // Las que con «Aceptar» hacen algo (guardar una posición) siguen puestas.
                if (currentTool == "select" || resultsShown != said) return;
                if (!stuck.TryGetValue(how, out var list)) stuck[how] = list = [];
                list.Add(id);
            }
            Try("Esc nada más elegirla", () => PressKey(Key.Escape));
            Try("Esc con el foco en un botón", () =>
            {
                QuickBarPanel.Children.OfType<FrameworkElement>().First().Focus();
                PressKey(Key.Escape);
            });
            Try("Esc a medias", () =>
            {
                Click(100, 250);
                Click(260, 180);
                for (var i = 0; i < 6 && currentTool != "select"; i++) PressKey(Key.Escape);
            });
            Try("Cancelar del botón derecho", () => RunCanvasMenu("cancel"));
            Try("Cancelar del botón derecho, a medias", () =>
            {
                Click(100, 250);
                RunCanvasMenu("cancel");
            });
            Try("Aceptar del botón derecho sin nada hecho", () => RunCanvasMenu("ok"));
            Try("volver a pulsar su botón", () =>
            {
                toolSince = 0;
                ribbon.Click(id);
            });
        }
        foreach (var (how, ids) in stuck)
        {
            Console.WriteLine($"Salir: no se sale con «{how}» de {ids.Count} de {tools.Count - 1}: {string.Join(", ", ids)}");
            wrong.Add($"con «{how}» no se sale de {ids.Count} herramientas");
        }
    }

    /// <summary>
    /// Mover el ratón no escribe en ningún campo. Cada cambio en un campo de texto se le cuenta al servicio de escritura de Windows, que de vez
    /// en cuando tarda décimas de segundo en contestar: eran los tirones de «Línea» y de casi todas las herramientas (0.52.1).
    /// </summary>
    private void CheckNothingIsTyped(List<string> wrong)
    {
        var typed = 0;
        void Changed(object sender, TextChangedEventArgs e) => typed++;
        AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Changed), true);
        var start = GbcSerializer.Serialize(ReviewPattern());
        var noisy = new List<string>();
        void Moving(string what)
        {
            typed = 0;
            for (var i = 0; i < 12; i++) Surface.SimulateMove(Surface.View.WorldToScreen(new Vec2(120 + i * 9, 240 - i * 4)));
            // Alguna vez sí puede cambiar: un valor escrito pasa de Ini a Fin cuando el ratón se acerca al otro extremo de la línea.
            if (typed > 6 && !noisy.Contains(what)) noisy.Add(what);
        }
        foreach (var id in tools.Keys)
        {
            editor.Reset(GbcSerializer.Deserialize(start));
            Surface.FitToDocument();
            Execute("select");
            Execute(id);
            Moving(id);
            foreach (var at in new[] { new Vec2(100, 250), new Vec2(260, 180) })
            {
                Surface.Simulate(MouseButton.Left, true, Surface.View.WorldToScreen(at));
                Surface.Simulate(MouseButton.Left, false, Surface.View.WorldToScreen(at));
                Moving(id);
            }
        }
        // Y arrastrar un punto elegido, que tiene sus X e Y en el panel.
        Execute("select");
        var point = editor.Document.Points[0];
        editor.SelectPoint(point.Id);
        Surface.Simulate(MouseButton.Left, true, Surface.View.WorldToScreen(point.Position));
        Moving("arrastrar un punto");
        Surface.Simulate(MouseButton.Left, false, Surface.View.WorldToScreen(point.Position));
        RemoveHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Changed));
        if (noisy.Count == 0) return;
        Console.WriteLine($"Escribe en los campos al mover el ratón: {string.Join(", ", noisy)}");
        wrong.Add($"mover el ratón escribe en los campos en {noisy.Count} herramientas");
    }
}

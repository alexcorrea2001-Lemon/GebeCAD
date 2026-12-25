using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using GebeCAD.Core.Update;

namespace GebeCAD.App;

public partial class App : Application
{
    public static AppVersion CurrentVersion { get; } =
        AppVersion.TryParse(Assembly.GetExecutingAssembly().GetName().Version?.ToString(3), out var v) ? v : new AppVersion(0, 0, 0);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Colores antes de abrir ninguna ventana (las ventanas toman los pinceles al cargarse).
        var startSettings = e.Args.Contains(SmokeTestArg) ? new UiSettings() : UiSettings.Load();
        Chrome.ThemeManager.Apply(e.Args.Contains(SmokeTestArg) ? GebeCAD.Core.Ui.AppTheme.Light : startSettings.Theme, startSettings.Accent);
        AddCompactStyles();
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => ErrorLog.Write(a.ExceptionObject as Exception);

        if (e.Args.Contains(SmokeTestArg))
        {
            RunSmokeTest();
            return;
        }

        var window = new global::GebeCAD.App.MainWindow(e.Args.FirstOrDefault());
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        UiSettings.Background.Flush();
        base.OnExit(e);
    }

    /// <summary>
    /// Estilos compactos basados en los del tema de Windows 11. Se crean al arrancar porque el tema
    /// solo está disponible en ejecución (un BasedOn en XAML no lo encontraría).
    /// </summary>
    private void AddCompactStyles()
    {
        Style Compact(Type type, Thickness padding)
        {
            var style = new Style(type, TryFindResource(type) as Style);
            style.Setters.Add(new Setter(System.Windows.Controls.Control.PaddingProperty, padding));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.MarginProperty, new Thickness(1, 0, 1, 0)));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.MinHeightProperty, 0.0));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.MinWidthProperty, 0.0));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.FontSizeProperty, 12.5));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, System.Windows.Media.Brushes.Transparent));
            style.Setters.Add(new Setter(System.Windows.Controls.Control.BorderThicknessProperty, new Thickness(0)));
            return style;
        }

        Resources["IconCommand"] = Compact(typeof(System.Windows.Controls.Button), new Thickness(8, 4, 8, 4));
        Resources["CompactToggle"] = Compact(typeof(System.Windows.Controls.Primitives.ToggleButton), new Thickness(8, 4, 8, 4));

    }

    private const string SmokeTestArg = "--smoke-test";
    private const string AllToolsArg = "--todas-las-herramientas";
    private const string ReadmeArg = "--capturas-readme";
    private bool smokeTest;

    /// <summary>
    /// Prueba de humo para la integración continua: abre la ventana real, dibuja un patrón, pasa por
    /// todas las herramientas y cierra. Código de salida 0 si todo fue bien, 1 si hubo cualquier error.
    /// </summary>
    private void RunSmokeTest()
    {
        smokeTest = true;
        var window = new global::GebeCAD.App.MainWindow(null, smokeTest: true);
        MainWindow = window;
        window.ContentRendered += (_, _) =>
        {
            try
            {
                if (Environment.GetCommandLineArgs().Contains(AllToolsArg))
                {
                    window.RunAllToolsSmokeTest();
                    Console.WriteLine("Repaso de herramientas correcto.");
                    window.CloseWithoutPrompt();
                    Shutdown(0);
                    return;
                }
                if (Environment.GetCommandLineArgs().Contains(ReadmeArg))
                {
                    window.SaveReadmeShots(Environment.GetEnvironmentVariable("GEBECAD_SCREENSHOTS") ?? "capturas");
                    window.CloseWithoutPrompt();
                    Shutdown(0);
                    return;
                }
                window.RunSmokeTest();
                var shots = Environment.GetEnvironmentVariable("GEBECAD_SCREENSHOTS");
                if (!string.IsNullOrEmpty(shots))
                {
                    System.IO.Directory.CreateDirectory(shots);
                    window.SaveScreenshot(System.IO.Path.Combine(shots, "ventana.png"));
                    window.PrepareCleanScreenshot();
                    window.SaveScreenshot(System.IO.Path.Combine(shots, "limpia.png"));
                    window.SaveSettingsScreenshot(System.IO.Path.Combine(shots, "ajustes.png"));
                }
                window.RunMarkerSmokeTest();
                if (!string.IsNullOrEmpty(shots)) window.SaveScreenshot(System.IO.Path.Combine(shots, "marcada.png"));
                window.LeaveMarkerMode();
                window.RunUiSmokeTest(string.IsNullOrEmpty(shots) ? null : shots);
                window.RunModifySmokeTest(string.IsNullOrEmpty(shots) ? null : shots);
                Console.WriteLine("Prueba de humo correcta.");
                window.CloseWithoutPrompt();
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Shutdown(1);
            }
        };
        window.Show();
    }

    private void OnDispatcherUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (smokeTest)
        {
            Console.Error.WriteLine(e.Exception);
            e.Handled = true;
            Shutdown(1);
            return;
        }
        var log = ErrorLog.Write(e.Exception);
        GebeCAD.App.Chrome.AppDialog.Tell(MainWindow, GebeCAD.App.Chrome.DialogKind.Error, "Se ha producido un error inesperado",
            "El programa sigue abierto; por precaución, guarda una copia con «Guardar como».\n\n" +
            $"Detalle: {e.Exception.Message}" + (log is null ? "" : $"\nRegistro: {log}"));
        e.Handled = true;
    }
}

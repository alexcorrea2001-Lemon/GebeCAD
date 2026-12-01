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

    private const string SmokeTestArg = "--smoke-test";
    private bool smokeTest;

    /// <summary>
    /// Prueba de humo para la integración continua: abre la ventana real, dibuja un patrón, pasa por
    /// todas las herramientas y cierra. Código de salida 0 si todo fue bien, 1 si hubo cualquier error.
    /// </summary>
    private void RunSmokeTest()
    {
        smokeTest = true;
        var window = new global::GebeCAD.App.MainWindow();
        MainWindow = window;
        window.ContentRendered += (_, _) =>
        {
            try
            {
                window.RunSmokeTest();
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
        MessageBox.Show(
            "Se ha producido un error inesperado. El programa sigue abierto; por precaución, guarda una copia con «Guardar como».\n\n" +
            $"Detalle: {e.Exception.Message}" + (log is null ? "" : $"\nRegistro: {log}"),
            "GEBECAD", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}

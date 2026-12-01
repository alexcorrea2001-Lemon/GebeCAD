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

        var window = new global::GebeCAD.App.MainWindow(e.Args.FirstOrDefault());
        MainWindow = window;
        window.Show();
    }

    private void OnDispatcherUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var log = ErrorLog.Write(e.Exception);
        MessageBox.Show(
            "Se ha producido un error inesperado. El programa sigue abierto; por precaución, guarda una copia con «Guardar como».\n\n" +
            $"Detalle: {e.Exception.Message}" + (log is null ? "" : $"\nRegistro: {log}"),
            "GEBECAD", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}

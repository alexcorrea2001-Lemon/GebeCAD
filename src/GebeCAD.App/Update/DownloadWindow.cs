using System.Windows;
using System.Windows.Controls;

namespace GebeCAD.App.Update;

/// <summary>Ventana de progreso de la descarga, con botón Cancelar.</summary>
internal sealed class DownloadWindow : Window
{
    private readonly ProgressBar bar = new() { Height = 18, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 8, 0, 12) };
    private readonly TextBlock text = new() { Text = "Descargando actualización…" };
    private readonly CancellationTokenSource cts = new();

    public DownloadWindow()
    {
        Title = "GEBECAD — Actualización";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var cancel = new Button { Content = "Cancelar", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 2, 12, 2) };
        cancel.Click += (_, _) => cts.Cancel();
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(text);
        panel.Children.Add(bar);
        panel.Children.Add(cancel);
        Content = panel;
        Closing += (_, _) => cts.Cancel();
    }

    public CancellationToken Token => cts.Token;

    public void Report(long received, long? total)
    {
        var mb = received / (1024.0 * 1024.0);
        if (total is > 0)
        {
            bar.IsIndeterminate = false;
            bar.Value = (double)received / total.Value;
            text.Text = $"Descargando actualización… {mb:0.0} de {total.Value / (1024.0 * 1024.0):0.0} MB";
        }
        else
        {
            bar.IsIndeterminate = true;
            text.Text = $"Descargando actualización… {mb:0.0} MB";
        }
    }

    public void SetStatus(string status)
    {
        bar.IsIndeterminate = true;
        text.Text = status;
    }
}

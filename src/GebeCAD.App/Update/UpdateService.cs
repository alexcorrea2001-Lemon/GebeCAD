using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using GebeCAD.App.Chrome;
using GebeCAD.Core.Update;

namespace GebeCAD.App.Update;

/// <summary>
/// «Buscar actualizaciones»: la única parte del programa que usa Internet, y solo cuando
/// el usuario la pide. Nada se instala sin verificar la firma.
/// </summary>
internal static class UpdateService
{
    private const long MaxDownloadBytes = 1024L * 1024 * 1024;
    private static readonly HttpClient Http = CreateClient();

    public static async Task CheckAndInstallAsync(MainWindow owner)
    {
        var layout = InstallLayout.FromAppDirectory(AppContext.BaseDirectory);
        if (layout is null)
        {
            Info(owner, "Las actualizaciones automáticas solo funcionan en la versión instalada desde el .zip oficial.");
            return;
        }

        var (release, problem) = await FetchLatestAsync();
        if (release is null)
        {
            if (AppDialog.Ask(owner, DialogKind.Warning, "Actualización", problem, ["Abrir la página de descarga", "Cerrar"], 0, 1) == 0) OpenPage();
            return;
        }

        if (release.Version <= App.CurrentVersion)
        {
            Info(owner, $"Ya tienes la última versión ({App.CurrentVersion}).");
            return;
        }

        var dialog = UpdateDialog(owner, release.Version.ToString(), App.CurrentVersion.ToString(), release.Notes);
        dialog.ShowDialog();
        if (dialog.Choice != 1) return;
        if (!owner.ConfirmDiscardChanges()) return;

        if (!await DownloadVerifyInstallAsync(owner, layout, release)) return;

        var launcher = Path.Combine(layout.Root, "GebeCAD.exe");
        var exe = File.Exists(launcher) ? launcher : layout.AppExe(release.Version);
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            Info(owner, $"La versión {release.Version} está instalada. Cierra GEBECAD y vuelve a abrirlo.");
            return;
        }
        owner.CloseWithoutPrompt();
    }

    /// <summary>
    /// Comprobación silenciosa al abrir (solo si el usuario lo activó en Ajustes): devuelve la versión
    /// nueva si la hay, o null. No muestra mensajes ni lanza errores.
    /// </summary>
    public static async Task<AppVersion?> CheckQuietlyAsync()
    {
        var (release, _) = await FetchLatestAsync();
        return release is not null && release.Version > App.CurrentVersion ? release.Version : null;
    }

    /// <summary>Mira si hay una versión nueva (1.1.0, para Ajustes): cuál, y lo que hay que decir.</summary>
    public static async Task<(AppVersion? Newer, string Says)> LookAsync()
    {
        var (release, problem) = await FetchLatestAsync();
        if (release is null) return (null, problem);
        if (release.Version <= App.CurrentVersion) return (null, "Ya tienes la última versión.");
        return InstallLayout.FromAppDirectory(AppContext.BaseDirectory) is null ? (null, $"Hay una versión nueva, la {release.Version}, pero solo se instala sola en la versión instalada.") : (release.Version, $"Hay una versión nueva: la {release.Version}.");
    }

    /// <summary>La última versión publicada; si no se puede saber, por qué.</summary>
    private static async Task<(ReleaseInfo? Release, string Problem)> FetchLatestAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var response = await Http.GetAsync(ReleaseInfo.LatestReleaseApi, cts.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return (null, "Todavía no hay ninguna versión publicada.");
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                // Demasiadas preguntas desde la misma conexión (también cuentan las de otros programas): la página normal no tiene ese límite (1.1.1).
                if (await FromPageAsync(cts.Token) is { } found) return (found, "");
                return (null, ReleaseInfo.TooMany(response.Headers.TryGetValues("X-RateLimit-Reset", out var reset) ? reset.FirstOrDefault() : null, DateTimeOffset.Now));
            }
            if (!response.IsSuccessStatusCode)
                return (null, $"No se ha podido comprobar si hay actualizaciones (GitHub respondió {(int)response.StatusCode}). Inténtalo más tarde.");
            var release = ReleaseInfo.ParseLatestRelease(await response.Content.ReadAsStringAsync(cts.Token));
            return (release, release is null ? "La última versión publicada no tiene un paquete válido para Windows. Inténtalo más tarde." : "");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return (null, "No se ha podido comprobar si hay actualizaciones. Revisa tu conexión a Internet.");
        }
    }

    /// <summary>La última versión, por la dirección a la que lleva la página de siempre. Null si tampoco contesta.</summary>
    internal static async Task<ReleaseInfo?> FromPageAsync(CancellationToken stop)
    {
        try
        {
            using var page = await Http.GetAsync(ReleaseInfo.LatestReleasePage, HttpCompletionOption.ResponseHeadersRead, stop);
            return page.IsSuccessStatusCode && page.RequestMessage?.RequestUri is { } landed ? ReleaseInfo.FromPage(landed) : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    /// <summary>Abre en el navegador la página de la última versión, para descargarla a mano.</summary>
    public static void OpenPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(ReleaseInfo.LatestReleasePage.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            // Sin navegador no hay nada que abrir.
        }
    }

    private static async Task<bool> DownloadVerifyInstallAsync(MainWindow owner, InstallLayout layout, ReleaseInfo release)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "GebeCAD-update");
        var zipPath = Path.Combine(tempDir, ReleaseInfo.ZipName(release.Version));
        var progress = new DownloadWindow { Owner = owner };
        owner.IsEnabled = false;
        progress.Show();
        try
        {
            Directory.CreateDirectory(tempDir);
            var signature = await Http.GetByteArrayAsync(release.SigUrl, progress.Token);
            await DownloadAsync(release.ZipUrl, zipPath, progress);

            progress.SetStatus("Comprobando la firma…");
            if (!await Task.Run(() => SignatureVerifier.VerifyFile(zipPath, signature)))
            {
                Warn(owner, "La firma del paquete descargado no es válida, así que no se ha instalado nada. Tu versión actual sigue intacta.");
                return false;
            }

            progress.SetStatus("Instalando…");
            await Task.Run(() => UpdateInstaller.Install(layout, zipPath, release.Version));
            return true;
        }
        catch (OperationCanceledException)
        {
            Info(owner, "Actualización cancelada. No se ha cambiado nada.");
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException
                                       or InvalidDataException or InvalidOperationException)
        {
            ErrorLog.Write(ex);
            Warn(owner, $"No se ha podido instalar la actualización. Tu versión actual sigue intacta.\n\n{ex.Message}");
            return false;
        }
        finally
        {
            progress.Close();
            owner.IsEnabled = true;
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch (IOException) { }
        }
    }

    private static async Task DownloadAsync(Uri url, string path, DownloadWindow progress)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, progress.Token);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        if (total > MaxDownloadBytes) throw new InvalidDataException("El paquete es demasiado grande.");

        await using var input = await response.Content.ReadAsStreamAsync(progress.Token);
        await using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, progress.Token)) > 0)
        {
            received += read;
            if (received > MaxDownloadBytes) throw new InvalidDataException("El paquete es demasiado grande.");
            await output.WriteAsync(buffer.AsMemory(0, read), progress.Token);
            progress.Report(received, total);
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 5 })
        {
            Timeout = TimeSpan.FromMinutes(15),
            MaxResponseContentBufferSize = 4 * 1024 * 1024,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"GebeCAD/{App.CurrentVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>Aviso de versión nueva: novedades con formato (enteras, con desplazamiento), «Más tarde» o «Instalar ahora».</summary>
    internal static AppDialog UpdateDialog(Window owner, string newVersion, string currentVersion, string notes)
    {
        const int MaxNotes = 20000;
        var text = notes.Length > MaxNotes ? notes[..MaxNotes] + "…" : notes;
        return new AppDialog(owner, DialogKind.Question, $"GEBECAD {newVersion} disponible", $"Tienes la {currentVersion}.",
            ["Más tarde", "Instalar ahora"], 1, 0,
            rich: text.Trim().Length > 0 ? text : null,
            footnote: "GEBECAD se cerrará y se volverá a abrir. Si tienes cambios sin guardar, te lo preguntaré antes.");
    }

    private static void Info(Window owner, string message) =>
        AppDialog.Tell(owner, DialogKind.Info, "Actualización", message);

    private static void Warn(Window owner, string message) =>
        AppDialog.Tell(owner, DialogKind.Warning, "Actualización", message);
}

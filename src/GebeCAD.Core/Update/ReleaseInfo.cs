using System.Text.Json;

namespace GebeCAD.Core.Update;

/// <summary>Publicación oficial disponible en GitHub.</summary>
public sealed record ReleaseInfo(AppVersion Version, string Notes, Uri ZipUrl, Uri SigUrl)
{
    public const string Owner = "alexcorrea2001-Lemon";
    public const string Repo = "GebeCAD";
    public static readonly Uri LatestReleaseApi = new($"https://api.github.com/repos/{Owner}/{Repo}/releases/latest");

    /// <summary>La página de siempre: lleva sola a la última versión.</summary>
    public static readonly Uri LatestReleasePage = new($"https://github.com/{Owner}/{Repo}/releases/latest");

    private const string TagPrefix = $"/{Owner}/{Repo}/releases/tag/";
    private const string DownloadPrefix = $"https://github.com/{Owner}/{Repo}/releases/download/";

    public static string ZipName(AppVersion v) => $"GebeCAD-{v}-win-x64.zip";

    /// <summary>Lee la respuesta de la API de GitHub. Devuelve null si falta algo o no es de confianza.</summary>
    public static ReleaseInfo? ParseLatestRelease(string githubJson)
    {
        try
        {
            using var jd = JsonDocument.Parse(githubJson);
            var root = jd.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String) return null;
            if (!AppVersion.TryParse(tag.GetString(), out var version)) return null;
            var notes = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString()! : "";
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;

            var zipName = ZipName(version);
            var zip = FindAsset(assets, zipName);
            var sig = FindAsset(assets, zipName + ".sig");
            return zip is null || sig is null ? null : new ReleaseInfo(version, notes, zip, sig);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// La versión según a dónde ha llevado <see cref="LatestReleasePage"/> (1.1.1): sirve cuando GitHub no deja preguntar más por su API. Los archivos se llaman
    /// siempre igual y su firma se comprueba igual que siempre. Null si no es la página de una versión de GEBECAD.
    /// </summary>
    public static ReleaseInfo? FromPage(Uri landed)
    {
        if (landed.Scheme != Uri.UriSchemeHttps || !landed.IsDefaultPort || !landed.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)) return null;
        if (!landed.AbsolutePath.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase) || !AppVersion.TryParse(landed.AbsolutePath[TagPrefix.Length..], out var version)) return null;
        var zip = $"{DownloadPrefix}v{version}/{ZipName(version)}";
        return new ReleaseInfo(version, "Lo nuevo de esta versión está en la página del proyecto: Ajustes → Acerca de.", new Uri(zip), new Uri(zip + ".sig"));
    }

    /// <summary>Qué decir cuando GitHub no contesta porque se le ha preguntado mucho desde la misma conexión. <paramref name="reset"/>: su cabecera con la hora a la que se puede volver.</summary>
    public static string TooMany(string? reset, DateTimeOffset now)
    {
        var when = "dentro de una hora";
        if (long.TryParse(reset, out var seconds) && seconds is > 0 and < 253_402_300_799 && DateTimeOffset.FromUnixTimeSeconds(seconds).ToOffset(now.Offset) is var back && back > now && back < now.AddHours(3))
            when = $"a partir de las {back.AddMinutes(1).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}";
        return $"GitHub no deja preguntar más veces por ahora desde esta conexión a Internet. Vuelve a probar {when}, o descárgala de su página.";
    }

    private static Uri? FindAsset(JsonElement assets, string name)
    {
        foreach (var a in assets.EnumerateArray())
        {
            if (a.ValueKind != JsonValueKind.Object) continue;
            if (!a.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String || n.GetString() != name) continue;
            if (!a.TryGetProperty("browser_download_url", out var u) || u.ValueKind != JsonValueKind.String) return null;
            var url = u.GetString()!;
            if (!url.StartsWith(DownloadPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
        }
        return null;
    }
}

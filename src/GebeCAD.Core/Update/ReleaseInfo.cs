using System.Text.Json;

namespace GebeCAD.Core.Update;

/// <summary>Publicación oficial disponible en GitHub.</summary>
public sealed record ReleaseInfo(AppVersion Version, string Notes, Uri ZipUrl, Uri SigUrl)
{
    public const string Owner = "alexcorrea2001-Lemon";
    public const string Repo = "GebeCAD";
    public static readonly Uri LatestReleaseApi = new($"https://api.github.com/repos/{Owner}/{Repo}/releases/latest");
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

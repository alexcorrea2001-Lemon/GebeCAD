using GebeCAD.Core.Update;

namespace GebeCAD.Core.Tests.Update;

public class ReleaseInfoTests
{
    private const string Base = "https://github.com/alexcorrea2001-Lemon/GebeCAD/releases/download/v0.2.0/";

    private static string Json(string tag = "v0.2.0", string zipUrl = Base + "GebeCAD-0.2.0-win-x64.zip", bool withSig = true) => $$"""
        { "tag_name": "{{tag}}", "body": "Novedades", "assets": [
            { "name": "GebeCAD-0.2.0-win-x64.zip", "browser_download_url": "{{zipUrl}}" }
            {{(withSig ? $$""", { "name": "GebeCAD-0.2.0-win-x64.zip.sig", "browser_download_url": "{{Base}}GebeCAD-0.2.0-win-x64.zip.sig" }""" : "")}}
        ] }
        """;

    [Fact]
    public void ParseLatestRelease_Valid()
    {
        var r = ReleaseInfo.ParseLatestRelease(Json())!;
        Assert.Equal(new AppVersion(0, 2, 0), r.Version);
        Assert.Equal("Novedades", r.Notes);
        Assert.Equal(new Uri(Base + "GebeCAD-0.2.0-win-x64.zip"), r.ZipUrl);
        Assert.Equal(new Uri(Base + "GebeCAD-0.2.0-win-x64.zip.sig"), r.SigUrl);
    }

    [Fact] public void ParseLatestRelease_LowercaseRepoUrl_Accepted() =>
        Assert.NotNull(ReleaseInfo.ParseLatestRelease(Json(zipUrl: "https://github.com/alexcorrea2001-lemon/gebecad/releases/download/v0.2.0/GebeCAD-0.2.0-win-x64.zip")));

    [Fact] public void ParseLatestRelease_MissingSig_Null() => Assert.Null(ReleaseInfo.ParseLatestRelease(Json(withSig: false)));
    [Fact] public void ParseLatestRelease_ForeignHost_Null() => Assert.Null(ReleaseInfo.ParseLatestRelease(Json(zipUrl: "https://evil.example.com/GebeCAD-0.2.0-win-x64.zip")));
    [Fact] public void ParseLatestRelease_HttpNotHttps_Null() => Assert.Null(ReleaseInfo.ParseLatestRelease(Json(zipUrl: "http://github.com/alexcorrea2001-Lemon/GebeCAD/releases/download/v0.2.0/GebeCAD-0.2.0-win-x64.zip")));
    [Fact] public void ParseLatestRelease_OtherRepo_Null() => Assert.Null(ReleaseInfo.ParseLatestRelease(Json(zipUrl: "https://github.com/someone/else/releases/download/v0.2.0/GebeCAD-0.2.0-win-x64.zip")));
    [Fact] public void ParseLatestRelease_BadTag_Null() => Assert.Null(ReleaseInfo.ParseLatestRelease(Json(tag: "latest")));
    [Fact] public void ParseLatestRelease_InvalidJson_Null() => Assert.Null(ReleaseInfo.ParseLatestRelease("{ not json"));
    [Fact] public void ParseLatestRelease_RateLimitMessage_Null() => Assert.Null(ReleaseInfo.ParseLatestRelease("""{ "message": "API rate limit exceeded" }"""));

    // 1.1.1: cuando GitHub no deja preguntar más por su API (403), la página de siempre lleva a la última versión.
    [Theory]
    [InlineData("https://github.com/alexcorrea2001-Lemon/GebeCAD/releases/tag/v1.2.3")]
    [InlineData("https://github.com/alexcorrea2001-lemon/gebecad/releases/tag/v1.2.3")]
    public void De_la_pagina_de_la_ultima_version_sale_lo_que_hay_que_descargar(string landed)
    {
        var r = ReleaseInfo.FromPage(new Uri(landed))!;
        Assert.Equal(new AppVersion(1, 2, 3), r.Version);
        Assert.Equal(new Uri("https://github.com/alexcorrea2001-Lemon/GebeCAD/releases/download/v1.2.3/GebeCAD-1.2.3-win-x64.zip"), r.ZipUrl);
        Assert.Equal(new Uri(r.ZipUrl + ".sig"), r.SigUrl);
    }

    [Theory]
    [InlineData("https://github.com/alexcorrea2001-Lemon/GebeCAD/releases")]
    [InlineData("https://github.com/otro/GebeCAD/releases/tag/v1.2.3")]
    [InlineData("https://example.com/alexcorrea2001-Lemon/GebeCAD/releases/tag/v1.2.3")]
    [InlineData("http://github.com/alexcorrea2001-Lemon/GebeCAD/releases/tag/v1.2.3")]
    [InlineData("https://github.com/alexcorrea2001-Lemon/GebeCAD/releases/tag/ultima")]
    [InlineData("https://github.com/alexcorrea2001-Lemon/GebeCAD/releases/tag/v1.2.3/otra")]
    public void Otra_pagina_no_vale(string landed) => Assert.Null(ReleaseInfo.FromPage(new Uri(landed)));

    [Fact]
    public void Cuando_GitHub_no_deja_preguntar_se_dice_la_hora()
    {
        var now = new DateTimeOffset(2026, 12, 25, 20, 10, 30, TimeSpan.FromHours(1));
        Assert.Contains("a partir de las 20:46", ReleaseInfo.TooMany(now.AddMinutes(35).ToUnixTimeSeconds().ToString(), now));
        Assert.Contains("dentro de una hora", ReleaseInfo.TooMany(null, now));
        Assert.Contains("dentro de una hora", ReleaseInfo.TooMany("nada", now));
        Assert.Contains("dentro de una hora", ReleaseInfo.TooMany(now.AddDays(2).ToUnixTimeSeconds().ToString(), now));
    }
}

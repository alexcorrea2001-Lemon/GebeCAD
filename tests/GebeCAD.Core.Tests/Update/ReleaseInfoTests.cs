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
}

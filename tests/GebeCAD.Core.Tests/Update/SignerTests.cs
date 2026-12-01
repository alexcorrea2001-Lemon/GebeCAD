using System.Security.Cryptography;
using GebeCAD.Core.Update;
using GebeCAD.Sign;

namespace GebeCAD.Core.Tests.Update;

public class SignerTests
{
    [Fact]
    public void SignThenVerify_RoundTrip()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "paquete");
            var sig = Signer.SignFile(path, key.ExportPkcs8PrivateKeyPem());
            Assert.Equal(64, sig.Length);
            Assert.True(SignatureVerifier.VerifyFile(path, sig, key.ExportSubjectPublicKeyInfoPem()));
            Assert.False(SignatureVerifier.VerifyFile(path, sig));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SignFile_BadKey_Throws() =>
        Assert.ThrowsAny<Exception>(() => Signer.SignFile(Path.GetTempFileName(), "no es una clave"));
    [Theory]
    [InlineData("sin-cabeceras")]
    [InlineData("crlf-y-espacios")]
    [InlineData("una-linea")]
    public void SignFile_AcceptsKeyPastedImperfectly(string variant)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = key.ExportPkcs8PrivateKeyPem();
        var body = string.Concat(pem.Split('\n').Where(l => !l.StartsWith("-----")));
        var pasted = variant switch
        {
            "sin-cabeceras" => body,
            "crlf-y-espacios" => "  " + pem.Replace("\n", "\r\n") + "\r\n  ",
            _ => pem.Replace("\n", " "),
        };
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "paquete");
            var sig = Signer.SignFile(path, pasted);
            Assert.True(SignatureVerifier.VerifyFile(path, sig, key.ExportSubjectPublicKeyInfoPem()));
        }
        finally { File.Delete(path); }
    }
}

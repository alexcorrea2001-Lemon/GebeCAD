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
}

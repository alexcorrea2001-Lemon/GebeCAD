using System.Security.Cryptography;
using GebeCAD.Core.Update;

namespace GebeCAD.Core.Tests.Update;

public class SignatureVerifierTests
{
    private static readonly byte[] Data = "contenido del zip"u8.ToArray();

    private static (string pub, byte[] sig) Sign(byte[] data)
    {
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (k.ExportSubjectPublicKeyInfoPem(), k.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    [Fact]
    public void Verify_Valid()
    {
        var (pub, sig) = Sign(Data);
        Assert.True(SignatureVerifier.Verify(Data, sig, pub));
    }

    [Fact]
    public void Verify_TamperedData_False()
    {
        var (pub, sig) = Sign(Data);
        var tampered = (byte[])Data.Clone();
        tampered[0] ^= 1;
        Assert.False(SignatureVerifier.Verify(tampered, sig, pub));
    }

    [Fact]
    public void Verify_WrongKey_False()
    {
        var (_, sig) = Sign(Data);
        var (otherPub, _) = Sign(Data);
        Assert.False(SignatureVerifier.Verify(Data, sig, otherPub));
    }

    [Fact]
    public void Verify_GarbageSig_False()
    {
        var (pub, _) = Sign(Data);
        Assert.False(SignatureVerifier.Verify(Data, new byte[] { 1, 2, 3 }, pub));
        Assert.False(SignatureVerifier.Verify(Data, new byte[64], pub));
    }

    [Fact]
    public void Verify_GarbageKey_False()
    {
        var (_, sig) = Sign(Data);
        Assert.False(SignatureVerifier.Verify(Data, sig, "no es una clave"));
    }

    [Fact]
    public void VerifyFile_Valid()
    {
        var (pub, sig) = Sign(Data);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, Data);
            Assert.True(SignatureVerifier.VerifyFile(path, sig, pub));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void EmbeddedPublicKey_IsValidP256() => Assert.True(SignatureVerifier.EmbeddedKeyIsValid());
}

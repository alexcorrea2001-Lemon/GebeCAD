using System.Security.Cryptography;

namespace GebeCAD.Core.Update;

/// <summary>
/// Comprueba que un paquete de actualización lo firmó el proyecto (ECDSA P-256, SHA-256,
/// firma IEEE P1363 de 64 bytes). La clave privada solo existe como secreto de GitHub Actions.
/// </summary>
public static class SignatureVerifier
{
    public const string PublicKeyPem = """
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAETaoh0M7XH5l0p7273S8YJnDIrCPl
sWWE08cLxteojecslUrNIdvfYIWVaZRcGXhIgox7wyTSHF2873SMrqRy2A==
-----END PUBLIC KEY-----
""";

    private const int SignatureLength = 64;

    public static bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, string? publicKeyPem = null)
    {
        if (signature.Length != SignatureLength) return false;
        try
        {
            using var ecdsa = Import(publicKeyPem ?? PublicKeyPem);
            return ecdsa.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    public static bool VerifyFile(string path, byte[] signature, string? publicKeyPem = null)
    {
        if (signature.Length != SignatureLength) return false;
        try
        {
            using var ecdsa = Import(publicKeyPem ?? PublicKeyPem);
            using var fs = File.OpenRead(path);
            return ecdsa.VerifyData(fs, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    public static bool EmbeddedKeyIsValid()
    {
        try
        {
            using var ecdsa = Import(PublicKeyPem);
            return ecdsa.KeySize == 256;
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    private static ECDsa Import(string pem)
    {
        var ecdsa = ECDsa.Create();
        try
        {
            ecdsa.ImportFromPem(pem);
            return ecdsa;
        }
        catch
        {
            ecdsa.Dispose();
            throw;
        }
    }
}

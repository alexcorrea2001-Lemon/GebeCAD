using System.Security.Cryptography;

namespace GebeCAD.Sign;

public static class Signer
{
    /// <summary>Firma ECDSA P-256 / SHA-256 en formato IEEE P1363 (64 bytes).</summary>
    public static byte[] SignFile(string path, string privateKeyPem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        if (key.KeySize != 256) throw new CryptographicException("La clave de firma debe ser P-256.");
        using var fs = File.OpenRead(path);
        return key.SignData(fs, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }
}

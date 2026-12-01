using System.Security.Cryptography;

namespace GebeCAD.Sign;

public static class Signer
{
    /// <summary>Firma ECDSA P-256 / SHA-256 en formato IEEE P1363 (64 bytes).</summary>
    public static byte[] SignFile(string path, string privateKeyPem)
    {
        using var key = ECDsa.Create();
        ImportKey(key, privateKeyPem);
        if (key.KeySize != 256) throw new CryptographicException("La clave de firma debe ser P-256.");
        using var fs = File.OpenRead(path);
        return key.SignData(fs, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    /// <summary>Acepta el PEM completo o solo su contenido en base64 (si se pegaron sin las líneas -----BEGIN/END-----).</summary>
    private static void ImportKey(ECDsa key, string text)
    {
        if (text.Contains("-----BEGIN", StringComparison.Ordinal))
        {
            key.ImportFromPem(text);
            return;
        }
        var der = Convert.FromBase64String(string.Concat(text.Where(c => !char.IsWhiteSpace(c))));
        try { key.ImportPkcs8PrivateKey(der, out _); }
        catch (CryptographicException) { key.ImportECPrivateKey(der, out _); }
    }
}

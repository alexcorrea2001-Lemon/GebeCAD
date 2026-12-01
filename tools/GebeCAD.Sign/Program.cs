using GebeCAD.Core.Update;
using GebeCAD.Sign;

// Uso: GebeCAD.Sign <paquete.zip> <salida.sig>
// La clave privada se lee de la variable de entorno GEBECAD_SIGNING_KEY (secreto de GitHub Actions).
if (args.Length != 2)
{
    Console.Error.WriteLine("Uso: GebeCAD.Sign <paquete.zip> <salida.sig>");
    return 2;
}

var pem = Environment.GetEnvironmentVariable("GEBECAD_SIGNING_KEY");
if (string.IsNullOrWhiteSpace(pem))
{
    Console.Error.WriteLine("Falta la variable GEBECAD_SIGNING_KEY.");
    return 2;
}

byte[] signature;
try
{
    signature = Signer.SignFile(args[0], pem);
}
catch (Exception e) when (e is ArgumentException or FormatException or System.Security.Cryptography.CryptographicException)
{
    Console.Error.WriteLine("El secreto GEBECAD_SIGNING_KEY no contiene una clave válida. Vuelve a pegar el contenido COMPLETO de GEBECAD_SIGNING_KEY.txt.");
    return 1;
}
if (!SignatureVerifier.VerifyFile(args[0], signature))
{
    Console.Error.WriteLine("La clave de firma no corresponde a la clave pública incluida en la aplicación.");
    return 1;
}

File.WriteAllBytes(args[1], signature);
Console.WriteLine($"Firmado: {args[1]}");
return 0;

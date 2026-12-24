using System.Globalization;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Ui;

/// <summary>Con qué se rellenan las piezas en el dibujo (0.54).</summary>
public enum PieceFillMode
{
    None,

    /// <summary>Cada pieza con su color.</summary>
    Piece,

    /// <summary>Las de una misma tela, del mismo color.</summary>
    Fabric,
}

/// <summary>Colores para elegir, y cuál le toca a cada pieza (0.54). Un color es «#RRGGBB».</summary>
public static class PieceColors
{
    public static IReadOnlyList<(string Name, string Hex)> Palette { get; } =
    [
        ("Rojo", "#D9534F"), ("Naranja", "#E07B39"), ("Ámbar", "#D9A41E"), ("Amarillo", "#C9B81A"),
        ("Lima", "#8DB53A"), ("Verde", "#4BA84F"), ("Verde agua", "#2FA58C"), ("Turquesa", "#2B9FB8"),
        ("Azul", "#3C8DD9"), ("Azul oscuro", "#3F5FB5"), ("Violeta", "#8E5CD6"), ("Rosa", "#C83E8C"),
        ("Marrón", "#94694A"), ("Gris", "#7C8794"), ("Gris oscuro", "#4A5563"), ("Negro", "#1F2933"),
    ];

    /// <summary>El color escrito siempre igual, o null si no lo es.</summary>
    public static string? Clean(string? hex) =>
        hex is { Length: 7 } && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb) ? $"#{rgb:X6}" : null;

    /// <summary>Color con el que se rellena esa pieza, o null si no se rellena. La que no tiene uno puesto lleva el que le toca por orden.</summary>
    public static string? FillOf(PatternDocument doc, PieceEntity piece, PieceFillMode mode)
    {
        static string At(int index) => Palette[((index * 5) + 8) % Palette.Count].Hex;
        switch (mode)
        {
            case PieceFillMode.Piece:
                return doc.InfoOfPiece(piece.Id).Color ?? At(doc.Pieces.ToList().FindIndex(p => p.Id == piece.Id));
            case PieceFillMode.Fabric:
                // Sin tela puesta va en gris: así se ve cuál falta.
                return doc.Model.CutOf(piece.Id)?.Fabric is { } fabric && doc.Model.Fabrics.ToList().FindIndex(f => f.Name == fabric) is >= 0 and var k ? At(k) : "#7C8794";
            default:
                return null;
        }
    }
}

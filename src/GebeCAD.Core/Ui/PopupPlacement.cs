using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Ui;

/// <summary>
/// Dónde abrir el recuadro de valores para que no tape lo que se está mirando: junto al cursor pero
/// separado, y del lado contrario a la línea que se está dibujando (más allá de su final).
/// </summary>
public static class PopupPlacement
{
    /// <summary>Separación (px) entre el cursor y el recuadro.</summary>
    public const double Gap = 28;

    /// <param name="cursor">Posición del cursor (px de pantalla, Y hacia abajo).</param>
    /// <param name="anchor">Inicio de la línea en curso (px), o null si no hay nada empezado.</param>
    /// <returns>Esquina superior izquierda del recuadro (px).</returns>
    public static Vec2 Place(Vec2 cursor, Vec2? anchor, double width, double height, double areaWidth, double areaHeight)
    {
        // Sin nada empezado: arriba a la derecha. Con línea: hacia donde apunta la línea, más allá del cursor.
        var right = anchor is not { } a || cursor.X >= a.X;
        var down = anchor is { } b && cursor.Y >= b.Y;

        double X(bool r) => r ? cursor.X + Gap : cursor.X - Gap - width;
        double Y(bool d) => d ? cursor.Y + Gap : cursor.Y - Gap - height;

        var x = X(right);
        if (x < 0 || x + width > areaWidth) x = X(!right);
        var y = Y(down);
        if (y < 0 || y + height > areaHeight) y = Y(!down);
        x = Math.Max(0, Math.Min(x, areaWidth - width));
        y = Math.Max(0, Math.Min(y, areaHeight - height));
        return new Vec2(x, y);
    }
}

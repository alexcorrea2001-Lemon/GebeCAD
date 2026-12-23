using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Lo que tuerce la foto un papel que no está plano del todo (0.50). Con dos fotos se sabe: lo que en la primera cae a un lado de la media de las
/// dos. Se usa para enseñar la foto corregida, y así lo que se calca encima (pinzas, hilo) también va a su sitio.
/// </summary>
public sealed class PhotoDrift
{
    private const double CellMm = 8;
    private const int Around = 10; // casillas

    private readonly Vec2 origin;
    private readonly double cell;
    private readonly Vec2[,] grid;

    private PhotoDrift(Vec2 origin, double cell, Vec2[,] grid) => (this.origin, this.cell, this.grid) = (origin, cell, grid);

    /// <summary><paramref name="pins"/>: sitios medidos (mm) y cuánto se separa de ellos lo que enseña la foto. Null si no hay ninguno.</summary>
    public static PhotoDrift? From(IReadOnlyList<(Vec2 At, Vec2 Shift)> pins)
    {
        if (pins.Count == 0) return null;
        var min = new Vec2(pins.Min(p => p.At.X), pins.Min(p => p.At.Y)) - new Vec2(Around * CellMm, Around * CellMm);
        var (w, h) = ((int)((pins.Max(p => p.At.X) - min.X) / CellMm) + Around + 2, (int)((pins.Max(p => p.At.Y) - min.Y) / CellMm) + Around + 2);
        var grid = new Vec2[w, h];
        Parallel.For(0, w, i =>
        {
            for (var j = 0; j < h; j++)
            {
                var at = min + new Vec2(i * CellMm, j * CellMm);
                var (sum, total) = (Vec2.Zero, 0.0);
                foreach (var (pin, shift) in pins)
                {
                    var d = (pin - at).Dot(pin - at);
                    var weight = 1 / ((d + 60) * (d + 60));
                    (sum, total) = (sum + (shift * weight), total + weight);
                }
                // Fuera de las piezas, poco a poco, nada.
                var rim = Math.Min(Math.Min(i, w - 1 - i), Math.Min(j, h - 1 - j));
                grid[i, j] = sum * (Math.Min(1, rim / (Around - 2.0)) / total);
            }
        });
        return new PhotoDrift(min, CellMm, grid);
    }

    public Vec2 At(Vec2 mm)
    {
        var (x, y) = ((mm.X - origin.X) / cell, (mm.Y - origin.Y) / cell);
        if (!(x >= 0 && y >= 0 && x < grid.GetLength(0) - 1 && y < grid.GetLength(1) - 1)) return Vec2.Zero;
        var (i, j) = ((int)x, (int)y);
        var (u, v) = (x - i, y - j);
        return (((grid[i, j] * (1 - u)) + (grid[i + 1, j] * u)) * (1 - v)) + (((grid[i, j + 1] * (1 - u)) + (grid[i + 1, j + 1] * u)) * v);
    }

    internal PhotoDrift Scaled(double factor)
    {
        var scaled = (Vec2[,])grid.Clone();
        for (var i = 0; i < grid.GetLength(0); i++)
            for (var j = 0; j < grid.GetLength(1); j++) scaled[i, j] *= factor;
        return new PhotoDrift(origin * factor, cell * factor, scaled);
    }
}

namespace GebeCAD.Core.Geometry;

/// <summary>
/// Geometría de una línea mixta: se parte en sus esquinas; cada tramo de dos puntos es recto y
/// cada tramo de tres o más es una curva suave (<see cref="CatmullRom"/>) por sus puntos.
/// </summary>
public static class LineGeometry
{
    /// <summary>Polilínea de la línea. Pasa exactamente por todos sus vértices.</summary>
    public static IReadOnlyList<Vec2> Sample(IReadOnlyList<Vec2> vertices, IReadOnlySet<int> corners,
        int segmentsPerSpan = CatmullRom.DefaultSegmentsPerSpan)
    {
        if (vertices.Count <= 2 || (corners.Count == 0 && vertices.Count >= 3))
            return vertices.Count <= 2 ? vertices.ToArray() : CatmullRom.Sample(vertices, segmentsPerSpan);
        var result = new List<Vec2>();
        foreach (var run in Runs(vertices.Count, corners))
        {
            var part = vertices.Skip(run.Start).Take(run.End - run.Start + 1).ToArray();
            var sampled = part.Length == 2 ? part : CatmullRom.Sample(part, segmentsPerSpan);
            result.AddRange(result.Count == 0 ? sampled : sampled.Skip(1));
        }
        return result;
    }

    /// <summary>Tramos entre esquinas: índices del primer y último vértice de cada uno.</summary>
    public static IReadOnlyList<(int Start, int End)> Runs(int count, IReadOnlySet<int> corners)
    {
        var runs = new List<(int, int)>();
        var start = 0;
        for (var i = 1; i < count; i++)
        {
            if (i == count - 1 || corners.Contains(i))
            {
                runs.Add((start, i));
                start = i;
            }
        }
        return runs;
    }

    /// <summary>Distancia a lo largo de la línea de cada vértice.</summary>
    public static double[] VertexAlongs(IReadOnlyList<Vec2> vertices, IReadOnlySet<int> corners)
    {
        var result = new double[vertices.Count];
        var offset = 0.0;
        foreach (var (start, end) in Runs(vertices.Count, corners))
        {
            var part = vertices.Skip(start).Take(end - start + 1).ToArray();
            var sampled = part.Length == 2 ? part : CatmullRom.Sample(part);
            var acc = 0.0;
            var k = 1;
            for (var j = 1; j < sampled.Count && k < part.Length; j++)
            {
                acc += sampled[j - 1].DistanceTo(sampled[j]);
                if (sampled[j].NearlyEquals(part[k], 1e-9))
                {
                    result[start + k] = offset + acc;
                    k++;
                }
            }
            // Puntos repetidos (eliminados al muestrear): misma distancia que el anterior.
            for (; k < part.Length; k++) result[start + k] = offset + acc;
            offset += acc;
        }
        return result;
    }

    /// <summary>
    /// Vértices desplazados en perpendicular: <paramref name="distance"/> positiva a la izquierda
    /// según el sentido de la línea. En las esquinas, inglete de los dos tramos.
    /// </summary>
    public static Vec2[] OffsetVertices(IReadOnlyList<Vec2> vertices, IReadOnlySet<int> corners, double distance)
    {
        var poly = Sample(vertices, corners);
        var alongs = VertexAlongs(vertices, corners);
        var length = Polyline.Length(poly);
        var result = new Vec2[vertices.Count];
        for (var i = 0; i < vertices.Count; i++)
        {
            var isCorner = i > 0 && i < vertices.Count - 1 && corners.Contains(i);
            if (!isCorner)
            {
                var (_, tangent) = Polyline.AtDistance(poly, alongs[i]);
                result[i] = vertices[i] + LeftNormal(tangent) * distance;
                continue;
            }
            var (_, before) = Polyline.AtDistance(poly, Math.Max(alongs[i] - 1e-6, 0));
            var (_, after) = Polyline.AtDistance(poly, Math.Min(alongs[i] + 1e-6, length));
            var n1 = LeftNormal(before);
            var n2 = LeftNormal(after);
            var denom = Math.Max(1 + n1.X * n2.X + n1.Y * n2.Y, 0.25);
            result[i] = vertices[i] + (n1 + n2) * (distance / denom);
        }
        return result;
    }

    private static Vec2 LeftNormal(Vec2 unitTangent) => new(-unitTangent.Y, unitTangent.X);
}

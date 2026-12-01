using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

public sealed class PointEntity
{
    internal PointEntity(int id, string name, Vec2 position)
    {
        Id = id;
        Name = name;
        Position = position;
    }

    public int Id { get; }
    public string Name { get; internal set; }
    public Vec2 Position { get; internal set; }
}

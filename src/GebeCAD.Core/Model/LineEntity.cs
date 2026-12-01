namespace GebeCAD.Core.Model;

public sealed record LineEntity(int Id, int StartPointId, int EndPointId)
{
    public bool Uses(int pointId) => StartPointId == pointId || EndPointId == pointId;

    public bool Connects(int a, int b) =>
        (StartPointId == a && EndPointId == b) || (StartPointId == b && EndPointId == a);
}

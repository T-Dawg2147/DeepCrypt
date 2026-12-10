namespace DeepCrypt.Engine;

public readonly record struct Pos(int X, int Y)
{
    public static Pos operator +(Pos a, Pos b) => new(a.X + b.X, a.Y + b.Y);
    public static Pos operator -(Pos a, Pos b) => new(a.X - b.X, a.Y - b.Y);

    public int DistanceTo(Pos o) => Math.Max(Math.Abs(X - o.X), Math.Abs(Y - o.Y));
    
    public override string ToString() => $"({X},{Y})";
}

public readonly record struct Room(int X, int Y, int W, int H)
{
    public Pos Center => new(X + W / 2, Y + H / 2);

    public bool Intersects(Room o) =>
        X <= o.X + o.W && X + W >= o.X && Y <= o.Y + o.H && Y + H >= o.Y;
}

public static class Dirs
{
    public static readonly Pos[] All =
    [
        new(0, -1), new(1, 0), new(0, 1), new(-1, 0),
        new(1, -1), new(1, 1), new(-1, 1), new(-1, -1)
    ];
}
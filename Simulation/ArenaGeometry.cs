namespace Tower;

public readonly struct ArenaPoint
{
    public int X { get; }
    public int Y { get; }

    public ArenaPoint(int x, int y) => (X, Y) = (x, y);
}

public readonly struct ArenaRect
{
    public int X { get; }
    public int Y { get; }
    public int Width { get; }
    public int Height { get; }
    public int Left => X;
    public int Top => Y;
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public ArenaPoint Center => new(X + Width / 2, Y + Height / 2);

    public ArenaRect(int x, int y, int width, int height) => (X, Y, Width, Height) = (x, y, width, height);
}

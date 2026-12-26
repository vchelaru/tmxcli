namespace TmxCli;

/// <summary>What a sloped collision shape tells about a tile: which sides of its cell are solid, and where the ground's surface enters and leaves it.</summary>
class SlopeTile
{
    /// <summary>By index in a wangid: whether that side is solid all along, or that corner is solid.</summary>
    public bool[] Solid { get; } = new bool[8];
    /// <summary>By index in a wangid: whether any of that side is solid, so that ground has to go on there. Corners are left out.</summary>
    public bool[] Touches { get; } = new bool[8];
    /// <summary>Whether it is ground that rises to the right.</summary>
    public bool Rises { get; }
    /// <summary>The surface's lower and higher end in pixels, Y down. X counts from the lower side of the cell. Null when it isn't sloped ground, such as a ceiling.</summary>
    public ((double X, double Y) Low, (double X, double Y) High)? Surface { get; }

    public TileShape Shape { get; }

    /// <summary>Shapes are drawn by hand, so their ends can be this many pixels off.</summary>
    public static double Close(int width, int height) => Math.Max(0.5, Math.Min(width, height) / 32.0);

    public SlopeTile(TileShape shape, int width, int height)
    {
        Shape = shape;
        double w = width, h = height;
        (double X, double Y)[] corners = [(w, 0), (w, h), (0, h), (0, 0)];
        // A corner is solid when a point just inside the cell is, but the tip of a slope that only touches it isn't.
        bool IsSolid(double x, double y) => shape.Contains(Math.Clamp(x, 0.02 * w, 0.98 * w), Math.Clamp(y, 0.02 * h, 0.98 * h));
        for (var i = 0; i < 4; i++)
        {
            // corners[i] is at index 2i + 1 of the wangid, and the side after it at 2i + 2.
            var (from, to, side) = (corners[i], corners[(i + 1) % 4], (2 * i + 2) % 8);
            Solid[2 * i + 1] = IsSolid(from.X, from.Y);
            Solid[side] = shape.Fills(from, to);
            Touches[side] = Enumerable.Range(1, 19).Count(n => IsSolid(from.X + (to.X - from.X) * n / 20, from.Y + (to.Y - from.Y) * n / 20)) > 1;
        }

        var points = shape.Points;
        var (left, right) = (points.Where(p => p.X == points.Min(q => q.X)).MinBy(p => p.Y), points.Where(p => p.X == points.Max(q => q.X)).MinBy(p => p.Y));
        // Along the top of the cell there is no surface: the ground goes on above.
        var atTop = points.Where(p => p.Y <= 0).Select(p => p.X).ToArray();
        if (left.Y <= 0) left = (atTop.Max(), 0);
        if (right.Y <= 0) right = (atTop.Min(), 0);
        if (left.X >= right.X || left.Y == right.Y) return;
        Rises = left.Y > right.Y;
        Surface = Rises ? (left, right) : ((w - right.X, right.Y), (w - left.X, left.Y));
    }
}

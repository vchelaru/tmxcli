namespace TmxCli;

/// <summary>The one collision shape of a tile: a convex polygon in pixels from the tile's top-left corner, Y down.</summary>
class TileShape
{
    public static readonly string[] Names = ["full", "top-half", "bottom-half", "left-half", "right-half"];

    public (double X, double Y)[] Points { get; }

    TileShape((double X, double Y)[] points) => Points = points;

    public static TileShape Rectangle(double x, double y, double width, double height) => new([(x, y), (x + width, y), (x + width, y + height), (x, y + height)]);

    public static TileShape Named(string name, int width, int height) => name switch
    {
        "full" => Rectangle(0, 0, width, height),
        "top-half" => Rectangle(0, 0, width, height / 2.0),
        "bottom-half" => Rectangle(0, height / 2.0, width, height / 2.0),
        "left-half" => Rectangle(0, 0, width / 2.0, height),
        "right-half" => Rectangle(width / 2.0, 0, width / 2.0, height),
        _ => throw new CliError($"--shape takes {string.Join(", ", Names)} or none: {name}. Give another shape's corners with --polygon"),
    };

    /// <param name="flips">The flips of the cell it is in, which are applied to the points.</param>
    public static TileShape Of(IEnumerable<(double X, double Y)> points, int width, int height, uint flips = 0) => new([.. points.Select(p =>
    {
        if ((flips & Gid.D) != 0) p = (p.Y, p.X);
        return (Math.Round((flips & Gid.H) != 0 ? width - p.X : p.X, 3), Math.Round((flips & Gid.V) != 0 ? height - p.Y : p.Y, 3));
    })]);

    /// <summary>A tile's shape, or null when it has none or anything but one plain rectangle or polygon.</summary>
    public static TileShape? Of(XmlElement? tile)
    {
        if (tile?.First("objectgroup") is not { } group || group.All("object").ToArray() is not [var only]) return null;
        var o = new MapObject(group, only);
        if (only["rotation"] is not (null or "0")) return null;
        return o.Shape switch
        {
            "rectangle" when o.Width > 0 && o.Height > 0 => Rectangle(o.X, o.Y, o.Width, o.Height),
            "polygon" => new([.. MapObject.ParsePoints(o.Points!["points"]!).Select(p => (o.X + p.X, o.Y + p.Y))]),
            _ => null,
        };
    }

    /// <summary>The corners of a polygon as --polygon takes them.</summary>
    public static (double X, double Y)[] ParsePolygon(string text)
    {
        var points = MapObject.ParsePoints(text);
        if (points.Length < 3) throw new CliError($"--polygon needs three corners or more, as \"0,16 16,0 16,16\": {text}");
        var turns = points.Select((p, i) => Turn(p, points[(i + 1) % points.Length], points[(i + 2) % points.Length])).Where(t => t != 0).Select(Math.Sign).Distinct().ToArray();
        return turns.Length == 1 ? points : throw new CliError($"--polygon must be convex: {text}");
    }

    /// <summary>The part of a polygon that is in a box, measured from the box's corner; null when nothing is.</summary>
    public static TileShape? Clip((double X, double Y)[] polygon, double left, double top, double width, double height)
    {
        IEnumerable<(double X, double Y)> points = polygon.Select(p => (p.X - left, p.Y - top));
        foreach (var (a, b, c) in new[] { (1.0, 0.0, 0.0), (-1, 0, width), (0, 1, 0), (0, -1, height) }) points = Cut([.. points], a, b, c);
        return Clean(points);
    }

    /// <summary>Keeps the side where a*x + b*y + c is 0 or more.</summary>
    static List<(double X, double Y)> Cut((double X, double Y)[] points, double a, double b, double c)
    {
        var kept = new List<(double, double)>();
        for (var i = 0; i < points.Length; i++)
        {
            var (from, to) = (points[i], points[(i + 1) % points.Length]);
            var (d, e) = (a * from.X + b * from.Y + c, a * to.X + b * to.Y + c);
            if (d >= 0) kept.Add(from);
            if (d > 0 != e > 0 && d != 0 && e != 0) kept.Add((from.X + (to.X - from.X) * d / (d - e), from.Y + (to.Y - from.Y) * d / (d - e)));
        }
        return kept;
    }

    static TileShape? Clean(IEnumerable<(double X, double Y)> points)
    {
        var list = points.Select(p => (X: Math.Round(p.X, 3), Y: Math.Round(p.Y, 3))).ToList();
        for (var i = 0; i < list.Count && list.Count > 0;)
            // A corner that is there twice or lies on a straight side goes.
            if (list.Count < 3 || Math.Abs(Turn(list[(i + list.Count - 1) % list.Count], list[i], list[(i + 1) % list.Count])) < 0.01) { list.RemoveAt(i); i = 0; }
            else i++;
        return list.Count < 3 ? null : new([.. list]);
    }

    static double Turn((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);

    public bool IsRectangle => Points.Length == 4 && Points.Select(p => p.X).Distinct().Count() == 2 && Points.Select(p => p.Y).Distinct().Count() == 2;

    /// <summary>Whether any side is neither level nor upright.</summary>
    public bool IsSlope => Points.Where((p, i) => Points[(i + 1) % Points.Length] is var q && p.X != q.X && p.Y != q.Y).Any();

    public (double Left, double Top, double Right, double Bottom) Bounds => (Points.Min(p => p.X), Points.Min(p => p.Y), Points.Max(p => p.X), Points.Max(p => p.Y));

    public bool Contains(double x, double y) => new CollisionShape("", Points).Contains(x, y);

    /// <summary>Whether one of its sides runs from one point to the other.</summary>
    public bool Fills((double X, double Y) a, (double X, double Y) b) => Points.Where((p, i) => Points[(i + 1) % Points.Length] is var q && ((p == a && q == b) || (p == b && q == a))).Any();

    public bool IsSameAs(TileShape other) => Points.Order().SequenceEqual(other.Points.Order());

    /// <summary>"full", another name, or the corners.</summary>
    public string Describe(int width, int height) => Names.FirstOrDefault(n => Named(n, width, height).IsSameAs(this)) ?? Text.Quote(PointList);

    string PointList => string.Join(" ", Points.Select(p => $"{Num.Format(p.X)},{Num.Format(p.Y)}"));

    /// <summary>The tile's object group as Tiled writes it.</summary>
    public string Render(TextEditor editor, string lead)
    {
        var inner = editor.Deeper(lead);
        var (left, top, right, bottom) = Bounds;
        var content = IsRectangle
            ? $"<object id=\"1\" x=\"{Num.Format(left)}\" y=\"{Num.Format(top)}\" width=\"{Num.Format(right - left)}\" height=\"{Num.Format(bottom - top)}\"{editor.SelfClose}"
            : $"<object id=\"1\" x=\"0\" y=\"0\">{editor.Deeper(inner)}<polygon points=\"{PointList}\"{editor.SelfClose}{inner}</object>";
        return $"<objectgroup draworder=\"index\" id=\"2\">{inner}{content}{lead}</objectgroup>";
    }
}

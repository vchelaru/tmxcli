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
        _ => throw new CliError($"--shape takes {string.Join(", ", Names)}, auto or none: {name}. Give another shape's corners with --polygon"),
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
        return turns.Length == 1 ? points : throw new CliError($"--polygon must be convex, since games collide with convex shapes only; give a simpler one: {text}");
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

    /// <summary>How well a suggested shape has to match the art: below this none is suggested, and below <see cref="Sure"/> it is marked.</summary>
    public const double Fits = 0.85, Sure = 0.95;

    /// <summary>A suggested cut keeps and takes away at least this much of the tile. Less is a rough edge or a decoration, and a level or upright one needs more.</summary>
    const double MinPart = 0.1, MinHalf = 0.2;

    /// <summary>The shape that covers a tile's visible pixels best: the whole tile, or the part on one side of a straight line.</summary>
    /// <returns>The shape, null when the tile is empty, and the share of pixels it gets right.</returns>
    public static (TileShape? Shape, double Match) Suggest(TilesetArt art, uint id)
    {
        var (width, height) = (art.TileWidth, art.TileHeight);
        var visible = new bool[width * height];
        for (var i = 0; i < visible.Length; i++) visible[i] = art.IsVisible(id, i % width, i / width);
        double area = visible.Length;
        var missing = visible.Count(v => !v);
        if (missing == visible.Length) return (null, 1);

        // A slope or a level goes from one side to the opposite one, so a rounded corner isn't taken for a slope. The ends are an eighth of a side apart.
        var steps = Enumerable.Range(0, 9).ToArray();
        var lines = (from i in steps from j in steps select ((0.0, height * i / 8.0), ((double)width, height * j / 8.0)))
            .Concat(from i in steps from j in steps select ((width * i / 8.0, 0.0), (width * j / 8.0, (double)height)));
        var (best, wrong, cost) = (default(((double X, double Y) From, (double X, double Y) To)?), 0, double.MaxValue);
        foreach (var line in lines)
            foreach (var (from, to) in new[] { line, (line.Item2, line.Item1) })
            {
                var (kept, min) = (Kept(from, to), area * (from.Item1 == to.Item1 || from.Item2 == to.Item2 ? MinHalf : MinPart));
                if (kept < min || kept > area - min) continue;
                // Pixels fit a few lines about equally well. The one that ends on a quarter is the likelier one, and meets the next tile's.
                var extra = new[] { from, to }.Count(p => p.Item1 * 4 % width != 0 || p.Item2 * 4 % height != 0) * 0.03 * area;
                var errors = 0;
                for (var i = 0; i < visible.Length && errors + extra < cost; i++)
                    if (visible[i] != (Turn(from, to, (i % width + 0.5, i / width + 0.5)) > 0)) errors++;
                if (errors + extra < cost) (best, wrong, cost) = ((from, to), errors, errors + extra);
            }

        // Rough edges are part of a full tile: a cut has to explain most of the empty pixels.
        if (best is not var (a, b) || wrong > missing / 3.0) return (Rectangle(0, 0, width, height), 1 - missing / area);
        return (Cut(a, b), 1 - wrong / area);

        TileShape? Cut((double X, double Y) a, (double X, double Y) b) => Clean(TileShape.Cut([(0, 0), (width, 0), (width, height), (0, height)], a.Y - b.Y, b.X - a.X, (b.Y - a.Y) * a.X - (b.X - a.X) * a.Y));

        double Kept((double X, double Y) a, (double X, double Y) b)
        {
            var p = Cut(a, b)?.Points ?? [];
            return Math.Abs(p.Select((q, i) => q.X * p[(i + 1) % p.Length].Y - p[(i + 1) % p.Length].X * q.Y).Sum()) / 2;
        }
    }
}

namespace TmxCli;

/// <summary>An object of an object group. Its place and size are in pixels from the map's top-left corner.</summary>
record MapObject(XmlElement Group, XmlElement Element)
{
    public int Id { get; } = int.Parse(Element["id"] ?? "0");
    public string? Type => Element["type"] ?? Element["class"];
    public double X => Number("x");
    public double Y => Number("y");
    public double Width => Number("width");
    public double Height => Number("height");

    public XmlElement? Points => Element.First("polygon") ?? Element.First("polyline");

    public string Shape => Element["template"] != null ? "template" : Element["gid"] != null ? "tile"
        : Element.Children.FirstOrDefault(c => c.Name != "properties")?.Name ?? "rectangle";

    /// <summary>Nothing when the tileset can't be read, so that a map on its own can still be listed.</summary>
    static string TypeOf(TmxMap map, uint gid)
    {
        try { return map.TypeOf(gid) is { } type ? $" ({type})" : ""; }
        catch (CliError) { return ""; }
    }

    double Number(string attribute) => Num.Parse(Element[attribute] ?? "0");

    /// <summary>The box around the shape, without its rotation.</summary>
    public (double Left, double Top, double Right, double Bottom) Bounds
    {
        get
        {
            if (Points is not { } shape) return Shape == "tile" ? (X, Y - Height, X + Width, Y) : (X, Y, X + Width, Y + Height);
            var points = ParsePoints(shape["points"]!);
            return (X + points.Min(p => p.X), Y + points.Min(p => p.Y), X + points.Max(p => p.X), Y + points.Max(p => p.Y));
        }
    }

    /// <summary>Whether any of it is in a box of cells. A point or line on the border between two cells is in the right or lower one.</summary>
    public bool IsIn(TmxMap map, CellBox box)
    {
        var (left, top, right, bottom) = Bounds;
        return Overlaps(left, right, box.Left * map.TileWidth, box.Right * map.TileWidth) && Overlaps(top, bottom, box.Top * map.TileHeight, box.Bottom * map.TileHeight);

        static bool Overlaps(double low, double high, int from, int to) => low < to && (high > from || low >= from);
    }

    public static (double X, double Y)[] ParsePoints(string points) => [.. points.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Num.ParsePair)];

    /// <summary>"12 rectangle "Name" Type at 16,32 size 8,8". With the map, a tile object's tile and the tile's type too.</summary>
    public string Describe(TmxMap? map = null)
    {
        var line = $"{Id} {Shape}";
        if (map != null && Shape == "tile" && uint.Parse(Element["gid"]!) is var gid)
            line += $" {map.TileName(gid)}{TypeOf(map, gid)}";
        if (Element["name"] is { Length: > 0 } name) line += $" name={Text.Quote(name)}";
        if (Type is { Length: > 0 } type) line += $" type={Text.Quote(type)}";
        line += $" at {Num.Format(X)},{Num.Format(Y)}";
        // The cell of its bottom left corner, which is its place.
        if (map != null && Shape == "tile") line += $" cell {Math.Floor(X / map.TileWidth)},{Math.Ceiling(Y / map.TileHeight) - 1}";
        if (Width != 0 || Height != 0) line += $" size {Num.Format(Width)},{Num.Format(Height)}";
        if (Points is { } points) line += $" points {points["points"]}";
        if (Number("rotation") != 0) line += $" rotation {Element["rotation"]}";
        if (Element["visible"] == "0") line += " hidden";
        return line;
    }
}

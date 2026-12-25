namespace TmxCli;

/// <summary>How --mirror reads a box: left to right (h), top to bottom (v), or as it is.</summary>
readonly record struct Mirror(bool X, bool Y)
{
    public static Mirror Parse(string? option) => option switch
    {
        null => new(false, false),
        "h" => new(true, false),
        "v" => new(false, true),
        _ => throw new CliError($"--mirror must be h or v, got {Text.Quote(option)}"),
    };

    /// <summary>The map cell of the box that ends up at column x and row y of the result.</summary>
    public (int X, int Y) CellIn(CellBox box, int x, int y) => (X ? box.Right - 1 - x : box.Left + x, Y ? box.Bottom - 1 - y : box.Top + y);

    /// <remarks>Tiled applies the diagonal flip before the other two, so toggling H or V mirrors a tile that is already flipped or rotated.</remarks>
    public uint Tile(uint gid) => gid == 0 ? 0 : gid ^ (X ? Gid.H : 0) ^ (Y ? Gid.V : 0);

    public CollisionShape Shape(CollisionShape shape, TmxMap map)
    {
        var (x, y) = (X, Y);
        return shape with { Points = [.. shape.Points.Select(p => (x ? map.TileWidth - p.X : p.X, y ? map.TileHeight - p.Y : p.Y))] };
    }
}

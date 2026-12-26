namespace TmxCli;

/// <summary>What a cell of terrain needs: a role, and the slope above it when that one has a tile of its own below it, else 0.</summary>
record struct TerrainNeed(TerrainRole Role, uint Slope)
{
    public override readonly string ToString() => Slope == 0 ? $"{Role}" : $"under a slope, {Role}";
}

/// <summary>Which cells of a layer are terrain and which of those are slopes. Tells what tile each cell needs.</summary>
class TerrainField(int width, int height, bool[] ground, uint[] slopes, TerrainTiles tiles)
{
    public bool[] Ground => ground;
    /// <summary>The slope tile in each cell, or 0.</summary>
    public uint[] Slopes => slopes;

    /// <summary>The cells beyond the open sides of a shape, and the shape's own, which are the only ones for which they count as terrain.</summary>
    readonly HashSet<int> beyond = [], opened = [];

    /// <summary>Takes terrain to go on past these sides of a shape.</summary>
    /// <param name="shape">The cells that were drawn.</param>
    public void Open(IReadOnlyCollection<int> shape, Sides sides)
    {
        opened.UnionWith(shape.Where(i => ground[i]));
        foreach (var (d, side) in new[] { (0, Sides.Top), (2, Sides.Right), (4, Sides.Bottom), (6, Sides.Left) })
            if (sides.HasFlag(side)) beyond.UnionWith(opened.Select(i => Next(i, d)).OfType<int>().Where(i => !ground[i] && !shape.Contains(i)));
    }

    bool GoesOn(int cell, int next) => ground[next] || (beyond.Contains(next) && opened.Contains(cell));

    public TerrainField Copy() => new(width, height, [.. ground], [.. slopes], tiles);

    /// <summary>The cell in a direction of the wangid, or null past the map.</summary>
    public int? Next(int cell, int direction)
    {
        var (dx, dy) = TerrainRole.Direction(direction);
        var (x, y) = (cell % width + dx, cell / width + dy);
        return x < 0 || y < 0 || x >= width || y >= height ? null : y * width + x;
    }

    SlopeTile? SlopeAt(int? cell) => cell is { } c && slopes[c] != 0 ? tiles.Slopes[slopes[c]] : null;

    public TerrainNeed NeedAt(int cell)
    {
        var above = Next(cell, 0) is { } top && SlopeAt(top) != null ? slopes[top] : 0;
        var role = TerrainRole.From(d =>
        {
            // The slope's art covers the top of the cell below it, whatever is beside the slope.
            if (above != 0 && d is 7 or 0 or 1) return true;
            // Terrain goes on past the map.
            if (Next(cell, d) is not { } next) return true;
            return GoesOn(cell, next) && (SlopeAt(next) is not { } slope || slope.Solid[(d + 4) % 8]);
        });
        return new(role, tiles.HasUnder(above) ? above : 0);
    }

    /// <summary>What is in the eight cells around one, as a number for each kind of cell.</summary>
    public int[] Around(int cell) => [.. Enumerable.Range(0, 8).Select(d => Next(cell, d) is not { } next ? -1 : !ground[next] ? -2 : slopes[next] != 0 ? -3 : NeedAt(next).Role is var role ? (int)role.Open + (role.Inner << 4) : 0)];

    /// <summary>The sides of a slope, as directions of the wangid, where its ground should go on but doesn't.</summary>
    public IEnumerable<int> LooseSides(int cell) => SlopeAt(cell) is { } slope ? new[] { 0, 2, 4, 6 }.Where(d => slope.Touches[d] && Next(cell, d) is { } next && !GoesOn(cell, next)) : [];
}

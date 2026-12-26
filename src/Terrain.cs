namespace TmxCli;

/// <summary>
/// Which art of a map is terrain, learned from the map itself: a tile that has collision nearly everywhere it is seen. Backgrounds and
/// decoration are seen mostly where there is none.
/// </summary>
class Terrain
{
    readonly TmxMap map;
    /// <summary>How many of the cells where a layer's tile is seen have collision, and how many there are.</summary>
    readonly Dictionary<(Layer Layer, uint Tile), (int Solid, int All)> seen = [];

    /// <summary>The layers whose art stands still with the collision.</summary>
    public Layer[] ArtLayers { get; }
    /// <summary>Each cell's collision types, or "" for none.</summary>
    public string[] Types { get; }

    public Terrain(TmxMap map, Collision collision)
    {
        this.map = map;
        ArtLayers = [.. map.Layers.Where(l => l.Visible && l.MovesWithMap)];
        Types = [.. collision.Of(map.Layers.Select(l => new CollisionLayer(l, false))).Select(shapes => string.Join(" ", shapes.Select(s => s.Type).Distinct().Order(StringComparer.Ordinal)))];
        for (var i = 0; i < Types.Length; i++)
            if (TopAt(i) is { } top && !IsInsideOfPlatform(i))
            {
                var (solid, all) = seen.GetValueOrDefault(top);
                seen[top] = (solid + (Types[i] != "" ? 1 : 0), all + 1);
            }
    }

    /// <summary>The layer and tile that is seen in a cell, or null.</summary>
    public (Layer Layer, uint Tile)? TopAt(int cell) => ArtLayers.LastOrDefault(l => l.Gids[cell] != 0) is { } layer ? (layer, Gid.WithoutFlips(layer.Gids[cell])) : null;

    /// <summary>Whether a tile has collision nearly everywhere. Not everywhere, since the cells that lack it are the mistakes to find.</summary>
    public bool IsTerrain(Layer layer, uint gid) => ShareOf(layer, gid) >= 0.8;

    /// <summary>Whether a tile has collision nearly nowhere.</summary>
    public bool IsScenery(Layer layer, uint gid) => ShareOf(layer, gid) <= 0.2;

    /// <summary>What a layer has most often where a tile of an art layer is seen.</summary>
    public uint UsualOn(Layer layer, Layer art, uint gid) =>
        Enumerable.Range(0, Types.Length).Where(i => TopAt(i) == (art, Gid.WithoutFlips(gid))).GroupBy(i => layer.Gids[i]).MaxBy(g => g.Count())?.Key ?? 0;

    double? ShareOf(Layer layer, uint gid) => seen.TryGetValue((layer, Gid.WithoutFlips(gid)), out var count) ? (double)count.Solid / count.All : null;

    /// <summary>
    /// Whether a cell without collision belongs to a platform that has another kind of collision only at its top, such as one-way.
    /// Its art is often the ground's.
    /// </summary>
    public bool IsInsideOfPlatform(int cell) => PlatformAt(cell) != null;

    /// <summary>The collision at the top of the platform that a cell without any is inside of, or null.</summary>
    string? PlatformAt(int cell)
    {
        if (Types[cell] != "" || TopAt(cell) is not var (layer, _)) return null;
        var above = cell;
        while (above >= 0 && Types[above] == "" && layer.Gids[above] != 0) above -= map.Width;
        return above >= 0 && layer.Gids[above] != 0 && Types[above] != MainType ? Types[above] : null;
    }

    /// <summary>
    /// The cells inside a platform that have the kind of collision of its top, such as one-way, below cells with none. Only kinds that the
    /// map has mostly at the top of terrain, which is where a layer's art begins, and not its usual collision.
    /// </summary>
    public IReadOnlyList<int> TopKindInside()
    {
        var found = new List<int>();
        foreach (var kind in Enumerable.Range(0, Types.Length).Where(i => Types[i] != "" && Types[i] != MainType && ArtAt(i).Length > 0).GroupBy(i => Types[i]))
            if (kind.Where(IsInside).ToArray() is { Length: > 0 } inside && inside.Length * 4 <= kind.Count()) found.AddRange(inside);
        found.Sort();
        return found;

        Layer[] ArtAt(int cell) => [.. ArtLayers.Where(l => l.Gids[cell] != 0 && !IsScenery(l, l.Gids[cell]))];
        bool IsInside(int cell) => cell >= map.Width && PlatformAt(cell - map.Width) == Types[cell] && ArtAt(cell).All(l => l.Gids[cell - map.Width] is not 0 and var above && !IsScenery(l, above));
    }

    /// <summary>The map's most common collision, which is that of its ground and walls.</summary>
    string MainType => field ??= Types.Where(t => t != "").GroupBy(t => t).MaxBy(g => g.Count())?.Key ?? "";
}

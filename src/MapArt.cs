namespace TmxCli;

/// <summary>The pixels of a map's tiles as they are in its cells, with their flips.</summary>
class MapArt(TmxMap map)
{
    readonly Dictionary<Tileset, TilesetArt?> arts = [];

    public int? Color(TilesetArt art, uint gid, int x, int y)
    {
        // Undone in the order opposite to the one in which a tile is flipped.
        if ((gid & Gid.V) != 0) y = art.TileHeight - 1 - y;
        if ((gid & Gid.H) != 0) x = art.TileWidth - 1 - x;
        if ((gid & Gid.D) != 0) (x, y) = (y, x);
        return art.Color(map.TileOf(gid).Id, x, y);
    }

    /// <summary>The pixels along a side, given as a direction of the wangid.</summary>
    public IEnumerable<int?> Edge(TilesetArt art, uint gid, int side) => side is 0 or 4
        ? Enumerable.Range(0, art.TileWidth).Select(x => Color(art, gid, x, side == 0 ? 0 : art.TileHeight - 1))
        : Enumerable.Range(0, art.TileHeight).Select(y => Color(art, gid, side == 6 ? 0 : art.TileWidth - 1, y));

    /// <summary>Whether two tiles look the same along these sides, so that one can be where the other is. Not known without a picture.</summary>
    public bool HaveSameEdges(uint a, uint b, IEnumerable<int> sides) => Of(a) is { } one && Of(b) is { } other && sides.All(s => Edge(one, a, s).SequenceEqual(Edge(other, b, s)));

    /// <summary>Null when there is no such picture, which painting can do without.</summary>
    public TilesetArt? Of(uint gid)
    {
        if (gid == 0) return null;
        var tileset = map.TileOf(gid).Tileset;
        if (arts.TryGetValue(tileset, out var known)) return known;
        try { return arts[tileset] = new(tileset.Details, map.TileWidth, map.TileHeight); }
        catch (CliError) { return arts[tileset] = null; }
    }
}

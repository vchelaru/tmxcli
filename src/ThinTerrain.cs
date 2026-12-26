namespace TmxCli;

/// <summary>Finds places where hardly any of a terrain is seen, since its edge tiles are mostly the ground around it: a strip of them between two edges is a sliver.</summary>
class ThinTerrain(TmxMap map, TerrainTiles tiles)
{
    /// <summary>How much of a tile's height or width a strip has to show.</summary>
    const double Least = 1 / 3.0;
    /// <summary>Colors this close are the same.</summary>
    const int SameColor = 12;

    readonly Dictionary<Tileset, TilesetArt?> arts = [];
    readonly Dictionary<uint, HashSet<int>?> colors = [];
    readonly Dictionary<(uint Tile, uint Outside, int Side), double> parts = [];
    readonly Dictionary<(uint Tile, int Side), uint[]> beside = [];

    /// <param name="art">The painted layer.</param>
    /// <param name="drawn">The cells to look at.</param>
    /// <returns>The cells of each thin strip, with the end that it runs into.</returns>
    public int[] Find(TerrainField field, uint[] art, IReadOnlyCollection<int> drawn)
    {
        var found = new HashSet<int>();
        // Across a strip that lies, and across one that stands.
        foreach (var (back, on, side, other) in new[] { (0, 4, 6, 2), (6, 2, 0, 4) })
            foreach (var start in drawn.Select(i => StartOf(i, back)).Distinct())
            {
                var strip = Strip(start, on);
                // One tile between two edges is made to be that thin.
                if (strip.Count < 2 || strip.Any(i => field.Slopes[i] != 0 || !IsGround(field.Next(i, side)) || !IsGround(field.Next(i, other)))) continue;
                if (field.Next(strip[0], back) is not { } before || field.Next(strip[^1], on) is not { } after) continue;
                if (Environment.GetEnvironmentVariable("DBG") != null) Console.Error.WriteLine($"{string.Join(" ", strip.Select(i => $"{i % map.Width},{i / map.Width}:{art[i]}"))} -> {strip.Sum(i => i == strip[0] ? Part(art[i], art[before], back) : i == strip[^1] ? Part(art[i], art[after], on) : Part(art[i], 0, on)):0.00}");
                if (strip.Sum(i => i == strip[0] ? Part(art[i], art[before], back) : i == strip[^1] ? Part(art[i], art[after], on) : Part(art[i], 0, on)) >= Least) continue;
                found.UnionWith(strip);
                foreach (var d in new[] { side, other })
                {
                    var end = Strip(StartOf(field.Next(strip[0], d)!.Value, back), on);
                    if (end.Count == strip.Count && field.Next(strip[0], d) == end[0] && end.All(i => field.Slopes[i] == 0 && !IsGround(field.Next(i, d)))) found.UnionWith(end);
                }
            }
        return [.. found.Order()];

        bool IsGround(int? cell) => cell is not { } c || field.Ground[c];

        int StartOf(int cell, int back)
        {
            while (field.Ground[cell] && field.Next(cell, back) is { } next && field.Ground[next]) cell = next;
            return cell;
        }

        List<int> Strip(int start, int on)
        {
            var strip = new List<int>();
            for (int? i = start; i is { } cell && field.Ground[cell]; i = field.Next(cell, on)) strip.Add(cell);
            return strip;
        }
    }

    /// <summary>How much of a tile is the terrain. All that isn't empty, or what has a color of the plain inside when the tile has the ground beside it in it too.</summary>
    double Part(uint gid, uint outside, int side)
    {
        if (parts.TryGetValue((gid, outside, side), out var known)) return known;
        return parts[(gid, outside, side)] = Read();

        double Read()
        {
            if (ArtOf(gid) is not { } art) return 1;
            var (width, height) = (art.TileWidth, art.TileHeight);
            var all = from y in Enumerable.Range(0, height) from x in Enumerable.Range(0, width) select Color(art, gid, x, y);
            var edge = side is 0 or 4 ? Enumerable.Range(0, width).Select(x => Color(art, gid, x, side == 0 ? 0 : height - 1)) : Enumerable.Range(0, height).Select(y => Color(art, gid, side == 6 ? 0 : width - 1, y));
            var hasGround = Beside(gid, side).Append(outside).Any(o => ColorsOf(o) is { } ground && edge.Count(c => c is { } color && IsIn(ground, color)) * 2 > edge.Count());
            if (!hasGround) return all.Count(c => c != null) / (double)(width * height);
            var inside = tiles.For(new(default, 0), out _, out _).Select(c => ColorsOf(c.Gid)).OfType<HashSet<int>>().ToArray();
            return inside.Length == 0 ? 1 : all.Count(c => c is { } color && inside.Any(i => IsIn(i, color))) / (double)(width * height);
        }
    }

    /// <summary>The ground that the map has beside a tile. What is there now can be something else, such as a road that the terrain was painted on.</summary>
    uint[] Beside(uint gid, int side)
    {
        if (beside.TryGetValue((gid, side), out var known)) return known;
        var (gids, (dx, dy)) = (map.FindLayer(tiles.Layer).Gids, TerrainRole.Direction(side));
        return beside[(gid, side)] = [.. Enumerable.Range(0, gids.Length).Where(i => gids[i] == gid && i % map.Width + dx >= 0 && i % map.Width + dx < map.Width && i / map.Width + dy >= 0 && i / map.Width + dy < map.Height)
            .Select(i => gids[i + dy * map.Width + dx]).Where(g => g != 0 && !tiles.Has(g)).Distinct()];
    }

    static bool IsIn(HashSet<int> colors, int color) => colors.Contains(color) || colors.Any(c => new[] { 0, 8, 16 }.All(bits => Math.Abs((c >> bits & 255) - (color >> bits & 255)) <= SameColor));

    HashSet<int>? ColorsOf(uint gid)
    {
        if (gid == 0) return null;
        if (colors.TryGetValue(gid, out var known)) return known;
        return colors[gid] = ArtOf(gid) is not { } art ? null : [.. (from y in Enumerable.Range(0, art.TileHeight) from x in Enumerable.Range(0, art.TileWidth) select Color(art, gid, x, y)).OfType<int>()];
    }

    int? Color(TilesetArt art, uint gid, int x, int y)
    {
        // Undone in the order opposite to the one in which a tile is flipped.
        if ((gid & Gid.V) != 0) y = art.TileHeight - 1 - y;
        if ((gid & Gid.H) != 0) x = art.TileWidth - 1 - x;
        if ((gid & Gid.D) != 0) (x, y) = (y, x);
        return art.Color(map.TileOf(gid).Id, x, y);
    }

    /// <summary>Null when there is no such picture, which painting can do without.</summary>
    TilesetArt? ArtOf(uint gid)
    {
        if (gid == 0) return null;
        var tileset = map.TileOf(gid).Tileset;
        if (arts.TryGetValue(tileset, out var known)) return known;
        try { return arts[tileset] = new(tileset.Details, map.TileWidth, map.TileHeight); }
        catch (CliError) { return arts[tileset] = null; }
    }
}

namespace TmxCli;

/// <param name="IsSure">Whether the evidence is clear enough to leave it at a glance.</param>
/// <param name="Why">What it comes from.</param>
record RoleGuess(TerrainRole Role, bool IsSure, string Why);

/// <summary>Suggests roles by how a map uses the tiles: a side is open when the cell there mostly has no tile of the terrain.</summary>
class MapGuess
{
    /// <summary>Fewer uses than this don't say much.</summary>
    const int FewUses = 3;

    /// <summary>By tile: how often it is used, and in each direction how often the terrain goes on, of the uses where that cell is on the map.</summary>
    readonly Dictionary<uint, (int Uses, int[] Same, int[] Seen)> counts = [];
    readonly string map;

    public MapGuess(TmxMap map, string tileset, IReadOnlyCollection<string> layers, IReadOnlySet<uint> terrain)
    {
        this.map = Path.GetFileName(map.File);
        var key = Path.GetFullPath(tileset).ToLowerInvariant();
        var set = map.Tilesets.FirstOrDefault(t => t.Source != null && t.Key == key)
            ?? throw new CliError($"{map.File} doesn't use {tileset}. Its tilesets: {string.Join(", ", map.Tilesets.Select(t => t.Source ?? $"{t.Name} (embedded)"))}");
        foreach (var layer in layers.Count == 0 ? map.Layers : [.. layers.Select(map.FindLayer)])
        {
            var cells = layer.Gids.Select(g => g != 0 && map.TileOf(g) is var (t, id) && t == set && terrain.Contains(id) ? id : (uint?)null).ToArray();
            for (var i = 0; i < cells.Length; i++)
            {
                // A flipped tile's sides are elsewhere, so it says nothing about the tile as it is on the image.
                if (cells[i] is not { } tile || Gid.FlipsOf(layer.Gids[i]) != 0) continue;
                if (!counts.TryGetValue(tile, out var count)) count = (0, new int[8], new int[8]);
                for (var d = 0; d < 8; d++)
                {
                    var (x, y) = (i % map.Width + TerrainRole.Direction(d).X, i / map.Width + TerrainRole.Direction(d).Y);
                    if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) continue;
                    count.Seen[d]++;
                    if (cells[y * map.Width + x] != null) count.Same[d]++;
                }
                counts[tile] = count with { Uses = count.Uses + 1 };
            }
        }
    }

    public RoleGuess? Of(uint id)
    {
        if (!counts.TryGetValue(id, out var count)) return null;
        // Past the map's edge the terrain is taken to go on.
        double Share(int d) => count.Seen[d] == 0 ? 1 : (double)count.Same[d] / count.Seen[d];
        var role = TerrainRole.From(d => Share(d) > 0.5);
        var agree = Enumerable.Range(0, 8).Where(d => d % 2 == 0 || (role.Reaches(d - 1) && role.Reaches((d + 1) % 8))).Min(d => Math.Max(Share(d), 1 - Share(d)));
        return new(role, count.Uses >= FewUses && agree >= 0.8, $"{count.Uses} uses in {map}, {agree * 100:0}% alike");
    }
}

/// <summary>Suggests roles from the art: a side is open when the pixels along it don't look like the terrain's plain inside tile.</summary>
class ArtGuess
{
    /// <summary>How much of a side or corner has to look like the inside for the terrain to go on there. An inner corner is often only a few pixels.</summary>
    const double PlainSide = 0.6, PlainCorner = 0.8;

    readonly TilesetArt art;
    readonly HashSet<int> inside;

    /// <summary>The plain inside tile that the others are compared with.</summary>
    public uint Fill { get; }

    public ArtGuess(TilesetArt art, uint[] terrain, uint? fill)
    {
        this.art = art;
        Fill = fill ?? FindFill(terrain);
        inside = ColorsOf(Fill, 0);
        if (inside.Count == 0) throw new CliError($"--fill {Fill} is an empty tile; give the plain inside tile of the terrain");
    }

    uint FindFill(uint[] terrain)
    {
        var common = terrain.SelectMany(Pixels).GroupBy(c => c).MaxBy(g => g.Count())?.Key;
        var best = terrain.Select(id =>
        {
            var middle = ColorsOf(id, 0.25);
            return (Id: id, Plain: middle.Count == 0 ? 0 : new[] { Sides.Top, Sides.Bottom, Sides.Left, Sides.Right }.Min(s => Strip(id, s, 0, 1, middle)), Common: Pixels(id).Count(c => c == common));
        }).OrderByDescending(t => Math.Round(t.Plain, 1)).ThenByDescending(t => t.Common).First();
        return best.Plain >= 0.8 ? best.Id : throw new CliError("none of the tiles looks like the terrain's plain inside; name it with --fill <id>");
    }

    IEnumerable<int> Pixels(uint id) => from y in Enumerable.Range(0, art.TileHeight) from x in Enumerable.Range(0, art.TileWidth) where art.Color(id, x, y) != null select art.Color(id, x, y)!.Value;

    /// <param name="border">How much of the tile to leave out on each side.</param>
    HashSet<int> ColorsOf(uint id, double border)
    {
        var (dx, dy) = ((int)(art.TileWidth * border), (int)(art.TileHeight * border));
        return [.. from y in Enumerable.Range(dy, art.TileHeight - 2 * dy) from x in Enumerable.Range(dx, art.TileWidth - 2 * dx) where art.Color(id, x, y) != null select art.Color(id, x, y)!.Value];
    }

    /// <summary>The share of a stretch of the tile's outermost pixels that have these colors.</summary>
    double Strip(uint id, Sides side, double from, double to, HashSet<int> colors)
    {
        var level = side is Sides.Top or Sides.Bottom;
        var (length, across) = level ? (art.TileWidth, art.TileHeight) : (art.TileHeight, art.TileWidth);
        var depth = Math.Max(1, across / 16);
        var (hits, all) = (0, 0);
        for (var i = (int)(from * length); i < (int)(to * length); i++)
            for (var d = 0; d < depth; d++, all++)
            {
                var into = side is Sides.Top or Sides.Left ? d : across - 1 - d;
                if (art.Color(id, level ? i : into, level ? into : i) is { } color && colors.Contains(color)) hits++;
            }
        return all == 0 ? 0 : (double)hits / all;
    }

    public RoleGuess? Of(uint id)
    {
        if (!Pixels(id).Any()) return null;
        // Where the terrain goes on, the edges of the sides next to it can take up either end or both.
        var sides = new[] { Sides.Top, Sides.Right, Sides.Bottom, Sides.Left }.Select(s => new[] { 0, 0.25, 0.5 }.Max(from => Strip(id, s, from, from + 0.5, inside))).ToArray();
        var corners = new[] { (true, false), (true, true), (false, true), (false, false) }.Select(c => Corner(id, c.Item1, c.Item2)).ToArray();
        var role = TerrainRole.From(d => d % 2 == 0 ? sides[d / 2] >= PlainSide : corners[d / 2] >= PlainCorner);
        var doubt = Enumerable.Range(0, 4).Select(i => Math.Abs(sides[i] - PlainSide) / (sides[i] >= PlainSide ? 1 - PlainSide : PlainSide))
            .Concat(Enumerable.Range(0, 4).Where(i => role.Reaches(2 * i) && role.Reaches((2 * i + 2) % 8)).Select(i => Math.Abs(corners[i] - PlainCorner) / (corners[i] >= PlainCorner ? 1 - PlainCorner : PlainCorner))).Min();
        return new(role, doubt >= 0.5, "from the art");
    }

    /// <summary>The share of the corner's quarter by quarter that looks like the inside.</summary>
    double Corner(uint id, bool right, bool bottom)
    {
        var (w, h) = (Math.Max(1, art.TileWidth / 4), Math.Max(1, art.TileHeight / 4));
        var hits = 0;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (art.Color(id, right ? art.TileWidth - 1 - x : x, bottom ? art.TileHeight - 1 - y : y) is { } color && inside.Contains(color)) hits++;
        return (double)hits / (w * h);
    }
}

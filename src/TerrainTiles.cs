namespace TmxCli;

/// <param name="Weight">Its probability in the tileset, by which it is picked among tiles that fit equally well.</param>
record TileChoice(uint Gid, double Weight);

/// <summary>The tiles of a terrain by what they are for, from the roles stored in the tileset. Tile numbers are those of the map.</summary>
class TerrainTiles
{
    readonly TmxMap map;
    readonly string terrain, file;
    readonly Dictionary<TerrainRole, List<TileChoice>> flat = [];
    /// <summary>Mirrored tiles for roles, where the tileset allows those.</summary>
    readonly Dictionary<TerrainRole, List<TileChoice>> mirrored = [];
    readonly Dictionary<uint, List<TileChoice>> under = [];
    readonly HashSet<uint> members = [];
    /// <summary>By the plain tile.</summary>
    readonly Dictionary<uint, TerrainRole> stored = [];
    readonly Dictionary<uint, double> slopeWeights = [];
    public Dictionary<uint, SlopeTile> Slopes { get; } = [];

    /// <summary>How the messages call it.</summary>
    public string Name => $"terrain {Text.Quote(terrain)}";
    /// <summary>The layer it is painted on.</summary>
    public string Layer { get; }
    /// <summary>Why mirrored tiles are allowed.</summary>
    public string MirrorReason => $"which {file} allows";

    TerrainTiles(TmxMap map, string terrain, string file, string layer) => (this.map, this.terrain, this.file, Layer) = (map, terrain, file, layer);

    /// <summary>What to do about a role that has no tile.</summary>
    public string Remedy(string role) => role.StartsWith("under a slope", StringComparison.Ordinal) ? "The cell below a slope with a tile of its own there needs terrain on all sides: draw more of it around that cell" : $"Give a tile of {file} that role with \"tmxcli terrain --name {Text.Quote(terrain)} --role <id>={role}\"";

    public bool Has(uint gid) => gid != 0 && members.Contains(Gid.WithoutFlips(gid));
    public bool HasUnder(uint slope) => under.ContainsKey(slope);
    bool HasInnerCorners => flat.Keys.Any(r => r.Inner != 0);

    /// <summary>The slope tile that a cell's tile is, or 0. It can be flipped in the map.</summary>
    public uint SlopeOf(uint gid)
    {
        if (Slopes.ContainsKey(gid)) return gid;
        if (!Slopes.ContainsKey(Gid.WithoutFlips(gid))) return 0;
        var (tileset, id) = map.TileOf(gid);
        Slopes[gid] = new(TileShape.Of(ShapeOf(tileset, id)!.Points, map.TileWidth, map.TileHeight, Gid.FlipsOf(gid)), map.TileWidth, map.TileHeight);
        slopeWeights[gid] = 0;
        return gid;
    }

    /// <summary>The slope tiles to build with.</summary>
    public IEnumerable<TileChoice> SlopeChoices(bool rises) => Slopes.Where(s => s.Value.Surface != null && s.Value.Rises == rises && slopeWeights[s.Key] > 0).Select(s => new TileChoice(s.Key, slopeWeights[s.Key]));

    /// <summary>The tiles that fit, or none.</summary>
    /// <param name="withoutCorner">Whether they are those without the inner corners, because the terrain has no art for any inner corner.</param>
    /// <param name="isMirrored">Whether they are mirrored tiles of the opposite side, since no plain one fits.</param>
    public IReadOnlyList<TileChoice> For(TerrainNeed need, out bool withoutCorner, out bool isMirrored)
    {
        withoutCorner = isMirrored = false;
        if (need.Slope != 0)
        {
            var below = under[need.Slope];
            if (need.Role == default) return below;
            // Where the plain inside goes below the slope, any other role can too.
            if (!below.All(b => flat.GetValueOrDefault(default, []).Any(f => f.Gid == b.Gid))) return [];
        }
        if (flat.TryGetValue(need.Role, out var found)) return found;
        if (isMirrored = mirrored.TryGetValue(need.Role, out found)) return found!;
        withoutCorner = need.Role.Inner != 0 && !HasInnerCorners;
        if (!withoutCorner) return [];
        var plain = need.Role with { Inner = 0 };
        if (flat.TryGetValue(plain, out found)) return found;
        return (isMirrored = mirrored.TryGetValue(plain, out found)) ? found! : [];
    }

    /// <summary>The roles that a tile is known to have. A mirrored one has the mirrored role.</summary>
    public TerrainRole[] RolesOf(uint gid) => stored.TryGetValue(Gid.WithoutFlips(gid), out var role) && (gid & Gid.D) == 0 ? [role.Flip(Gid.FlipsOf(gid))] : [];

    static TileShape? ShapeOf(Tileset tileset, uint id) => TileShape.Of(tileset.Details.Element.All("tile").FirstOrDefault(t => t["id"] == $"{id}"));

    /// <summary>The sets of a terrain in one of the map's tilesets: one that follows Tiled's own rules, or those with its roles and slopes.</summary>
    /// <param name="name">Its name, or tileset:name when several tilesets have one of that name.</param>
    public static (Tileset Tileset, WangSet[] Sets) Find(TmxMap map, string name)
    {
        var all = map.Tilesets.SelectMany(t => WangSet.AllOf(t.Details.Element, t.Details.File).Select(s => (Tileset: t, Set: s))).ToArray();
        var hits = all.Where(s => s.Set.Terrain == name || $"{s.Tileset.Name}:{s.Set.Terrain}" == name).ToArray();
        if (hits.Length == 0)
            throw new CliError($"{map.File}: no tileset has a terrain named {Text.Quote(name)}. Terrains: {string.Join(", ", all.Select(s => Text.Quote(s.Set.Terrain)).Distinct().DefaultIfEmpty("none"))}. Store one with \"tmxcli terrain\"");
        if (hits.Select(h => h.Tileset).Distinct().ToArray() is { Length: > 1 } several)
            throw new CliError($"several tilesets have a terrain named {Text.Quote(name)}; pass --terrain {string.Join(" or ", several.Select(t => Text.Quote($"{t.Name}:{hits[0].Set.Terrain}")))}");
        var (tileset, sets) = (hits[0].Tileset, hits.Select(h => h.Set).ToArray());
        if (sets.All(s => s.IsByRoles)) return (tileset, sets);
        return sets.Where(s => !s.IsSlopes).ToArray() is [var only] ? (tileset, [only])
            : throw new CliError($"{Path.GetFileName(tileset.Details.File)} has several terrain sets named {Text.Quote(hits[0].Set.Terrain)}; rename one in Tiled first");
    }

    /// <summary>The layer to paint on, which a map with only one doesn't need to be told.</summary>
    public static string LayerOf(TmxMap map, string? toLayer) => toLayer != null ? map.FindLayer(toLayer).Name : map.Layers is [var only] ? only.Name : throw new CliError($"pass --to-layer <name>, the layer to paint on. Layers: {string.Join(", ", map.Layers.Select(l => Text.Quote(l.Name)))}");

    /// <summary>The terrain whose roles are stored in these sets.</summary>
    public static TerrainTiles Stored(TmxMap map, Tileset tileset, WangSet[] hits, string layer)
    {
        var terrain = hits[0].Terrain;
        var file = Path.GetFileName(tileset.Details.File);
        var result = new TerrainTiles(map, terrain, file, layer);
        var weights = tileset.Details.Element.All("tile").Where(t => t["probability"] != null).ToDictionary(t => uint.Parse(t["id"]!), t => Num.Parse(t["probability"]!));
        TileChoice Choice(uint id) => new(map.GidOf(tileset, id), weights.GetValueOrDefault(id, 1));

        foreach (var (id, wangId) in hits.Where(h => !h.IsSlopes).SelectMany(h => h.Tiles))
        {
            result.members.Add(map.GidOf(tileset, id));
            if (TerrainRole.Of(wangId, 1) is { } role) Add(result.flat, result.stored[map.GidOf(tileset, id)] = role, Choice(id));
        }
        // As in Tiled, a mirrored tile has the mirrored role. It is used where no plain one has that.
        var allowed = hits[0].Flips.Where(f => f != 0).ToArray();
        result.AddMirrored(allowed);
        var slopes = hits.Where(h => h.IsSlopes).SelectMany(h => h.Tiles).ToArray();
        foreach (var (id, wangId) in slopes)
        {
            var choice = Choice(id);
            result.members.Add(choice.Gid);
            if (WangSet.IsUnder(wangId)) continue;
            if (ShapeOf(tileset, id) is not { IsSlope: true } shape)
                throw new CliError($"slope {tileset.Name}:{id} of {Text.Quote(terrain)} has no sloped collision shape any more; give it one with \"tmxcli tile --id {id} --polygon\", or take it out with \"tmxcli terrain --remove {id}\"");
            result.Slopes[choice.Gid] = new(shape, map.TileWidth, map.TileHeight);
            result.slopeWeights[choice.Gid] = choice.Weight;
        }
        foreach (var flips in allowed)
            foreach (var gid in result.Slopes.Keys.Where(g => Gid.FlipsOf(g) == 0).ToArray())
            {
                var shape = TileShape.Of(ShapeOf(tileset, map.TileOf(gid).Id)!.Points, map.TileWidth, map.TileHeight, flips);
                if (new SlopeTile(shape, map.TileWidth, map.TileHeight) is not { Surface: { } surface } slope || result.Slopes.Values.Any(s => s.Rises == slope.Rises && s.Surface == surface)) continue;
                result.Slopes[gid | flips] = slope;
                result.slopeWeights[gid | flips] = result.slopeWeights[gid];
            }
        foreach (var (tile, above) in hits.Where(h => h.IsSlopes).SelectMany(h => h.Under))
            foreach (var slope in above.Select(s => map.GidOf(tileset, s)))
            {
                var choice = Choice(Gid.WithoutFlips(tile));
                Add(result.under, slope, choice with { Gid = choice.Gid | Gid.FlipsOf(tile) });
                if (result.Slopes.ContainsKey(slope | Gid.H)) Add(result.under, slope | Gid.H, choice with { Gid = choice.Gid | (Gid.FlipsOf(tile) ^ Gid.H) });
            }
        return result;
    }

    /// <summary>Gives the roles without a tile the mirrored tiles of the mirrored role. With fewer flips first.</summary>
    void AddMirrored(uint[] allowed)
    {
        foreach (var flip in allowed)
        {
            var had = mirrored.Keys.ToHashSet();
            foreach (var (role, choices) in flat)
                if (role.Flip(flip) is var other && other != role && !had.Contains(other))
                    foreach (var choice in choices) Add(mirrored, other, choice with { Gid = choice.Gid | flip });
        }
    }

    static void Add<T>(Dictionary<T, List<TileChoice>> lists, T key, TileChoice choice) where T : notnull
    {
        if (!lists.TryGetValue(key, out var list)) lists[key] = list = [];
        list.Add(choice);
    }
}

namespace TmxCli;

/// <param name="Weight">How often it is picked among tiles that fit equally well.</param>
/// <param name="Around">What was around it each time it was seen in an example, as <see cref="TerrainField.Around"/> tells it. Null for a stored role.</param>
record TileChoice(uint Gid, double Weight, List<int[]>? Around = null);

/// <summary>
/// The tiles of a terrain by what they are for, and what goes with them on the collision layers. They come from the roles stored in the
/// tileset, or from terrain that is already in a map. Tile numbers are those of the map that is painted on.
/// </summary>
class TerrainTiles
{
    readonly TmxMap map;
    readonly Dictionary<TerrainRole, List<TileChoice>> flat = [];
    /// <summary>Mirrored tiles for roles, where those are allowed.</summary>
    readonly Dictionary<TerrainRole, List<TileChoice>> mirrored = [];
    /// <summary>Why mirrored tiles are allowed.</summary>
    public string MirrorReason { get; private set; } = "";
    readonly Dictionary<uint, List<TileChoice>> under = [];
    readonly HashSet<uint> members = [];
    /// <summary>What is on the other layers, by the cell's role or its slope tile. Null where that wasn't seen.</summary>
    readonly Dictionary<TerrainRole, List<uint?>> companions = [];
    readonly Dictionary<uint, List<uint?>> slopeCompanions = [];
    /// <summary>The type at the top of the terrain by layer, such as solid or one-way, or null for none.</summary>
    readonly Dictionary<string, string?> kinds = [];
    /// <summary>What was found at the top of any of the terrain.</summary>
    readonly HashSet<(string Layer, uint Gid)> alsoSeen = [];
    /// <summary>The open sides of roles, as directions of the wangid, that an example showed with nothing beyond, and with tiles of something else.</summary>
    readonly HashSet<(TerrainRole Role, int Side)> seenOpen = [], seenAgainst = [];
    /// <summary>Kept here since many shapes can be tried with the same tiles.</summary>
    public ThinTerrain Thin => thin ??= new(map, this, Pixels);
    ThinTerrain? thin;
    public MapArt Pixels { get; }
    /// <summary>The map as it is before anything is painted, kept for the same reason.</summary>
    OpenCells Open => open ??= new(map);
    OpenCells? open;

    /// <summary>What the example or the map mixes. Roles whose tiles have a probability in the tileset are left out.</summary>
    readonly TileMix mix = new(), mirroredMix = new();
    /// <summary>What stands on the terrain, by its layer. 0 is a place that has nothing.</summary>
    public Lazy<(string Layer, TileMix Mix)[]> Standing { get; private set; } = new([]);
    /// <summary>Tiles without a stored role that are in the middle of the terrain in the map, with the role they have there.</summary>
    public (uint Gid, TerrainRole Role, int Count)[] WithoutRole { get; private set; } = [];

    /// <summary>The roles and the tiles that have a side in the open, with nothing solid on another layer there either.</summary>
    readonly HashSet<(TerrainRole Role, int Side)> inAir = [];
    readonly HashSet<(uint Gid, int Side)> tilesInAir = [];
    /// <summary>The example's tiles that have an edge at a side.</summary>
    readonly HashSet<uint> edgeTiles = [];
    /// <summary>The example's cells that show an edge where the terrain goes on, since blocks are stacked there.</summary>
    public List<int> Seams { get; } = [];
    /// <summary>What the example has besides it.</summary>
    public List<string> LeftOut { get; } = [];
    /// <summary>Boxes elsewhere in the example's map, with their layers, that can have tiles for roles it lacks.</summary>
    public Lazy<(CellBox Box, string Layer)[]> Places { get; private set; } = new([]);
    /// <summary>Lines for "tmxcli batch" that paint cells with blocks instead, which join or not. Null when there are none.</summary>
    public Func<HashSet<int>, HashSet<uint>, bool, string?>? AsBlocks { get; private set; }
    /// <summary>The same terrain with the roles that it lacks from other places.</summary>
    public Func<(CellBox Box, string Layer)[], TerrainTiles>? With { get; private set; }
    /// <summary>Whether a flipped tile of the terrain is terrain too. Its role isn't known.</summary>
    readonly bool isStored;

    /// <summary>How the messages call it.</summary>
    public string Name { get; }
    /// <summary>The layer the art is painted on.</summary>
    public string Layer { get; private set; } = "";
    /// <summary>The layers with what goes with the art, such as collision.</summary>
    public string[] Others { get; private set; } = [];
    public Dictionary<uint, SlopeTile> Slopes { get; } = [];
    readonly Dictionary<uint, double> slopeWeights = [];
    /// <summary>What to do about a role that has no tile.</summary>
    public Func<string, string> Remedy { get; }
    /// <summary>What to do about tiles of the terrain that it doesn't have.</summary>
    public string Include => isStored ? "give them roles too" : "add a --like box that has them";
    public List<string> Notes { get; } = [];

    TerrainTiles(TmxMap map, string name, bool isStored, Func<string, string> remedy) => (this.map, Name, this.isStored, Remedy, Pixels) = (map, name, isStored, remedy, new(map));

    public bool Has(uint gid) => gid != 0 && members.Contains(isStored ? Gid.WithoutFlips(gid) : gid);
    public bool HasUnder(uint slope) => under.ContainsKey(slope);
    public bool IsUnclear(TerrainRole role, int side) => seenAgainst.Contains((role, side)) && !seenOpen.Contains((role, side));
    /// <summary>Whether there is art for inner corners. A map can also have the plain inside there, which is none.</summary>
    bool HasInnerCorners => flat.Any(f => f.Key.Inner != 0 && f.Value.Any(c => !flat.Any(p => p.Key.Inner == 0 && p.Value.Any(q => q.Gid == c.Gid))));

    /// <summary>The slope tile that a cell's tile is, or 0. A stored one can be flipped in the map.</summary>
    public uint SlopeOf(uint gid)
    {
        if (Slopes.ContainsKey(gid)) return gid;
        if (!isStored || !Slopes.ContainsKey(Gid.WithoutFlips(gid))) return 0;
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

    /// <summary>Mirrored tiles for a role that the example shows with an edge only against other tiles, when they have there the edge that the opposite side has in the open.</summary>
    /// <param name="side">The side, as a direction of the wangid.</param>
    /// <param name="art">The layer to paint on, as it was.</param>
    /// <param name="beside">The cell at that side. The map's collision is only read when there are such tiles.</param>
    public IReadOnlyList<TileChoice> InTheOpen(TerrainRole role, int side, uint[] art, int beside) => mirrored.GetValueOrDefault(role, []) is var found && found.Count > 0
        && !flat.GetValueOrDefault(role, []).Any(c => tilesInAir.Contains((c.Gid, side)))
        && Gid.Mirrored.Any(f => found.Any(c => Gid.FlipsOf(c.Gid) == f) && MirroredSide(side, f) != side && inAir.Contains((role.Flip(f), MirroredSide(side, f)))) && Open.IsOpen(art, beside) ? found : [];

    /// <summary>Whether a cell of the map has nothing solid.</summary>
    public bool IsClear(int cell) => Open.IsClear(cell);

    public static int MirroredSide(int side, uint flips) => ((flips & Gid.H) != 0, (flips & Gid.V) != 0) switch { (true, true) => (side + 4) % 8, (true, false) => (8 - side) % 8, (false, true) => (12 - side) % 8, _ => side };

    /// <summary>What the tiles of a role are mixed like, or null when only their weights tell.</summary>
    public MixRole? MixOf(TerrainRole role, bool isMirrored) => (isMirrored ? mirroredMix : mix) is var from && from.Mixes(role) ? new(from, role) : null;

    public string MixReason(MixRole? from) => from == null ? "by their probability in the tileset" : isStored ? "as the map has them" : "as the example has them";

    void MirrorMix()
    {
        foreach (var flip in Gid.Mirrored.Skip(1)) mirroredMix.SeeMirrored(mix, flip, (role, gid) => mirrored.GetValueOrDefault(role, []).Any(c => c.Gid == gid));
    }

    /// <summary>What <see cref="TileMix.See"/> takes: what is at the sides of a level cell.</summary>
    static (uint, bool)?[] Beside(TerrainField field, uint[] gids, int cell)
    {
        var need = field.NeedAt(cell);
        return [.. new[] { 0, 2, 4, 6 }.Select(d => field.Next(cell, d) is { } next ? (field.Ground[next] ? gids[next] : 0, field.Ground[next] && field.Slopes[next] == 0 && field.NeedAt(next) == need) : ((uint, bool)?)null)];
    }

    /// <summary>The role under which things that stand on terrain are counted.</summary>
    public static readonly TerrainRole Top = new(Sides.Top, 0);

    /// <summary>What stands on terrain, one cell high and without collision or a type, on each layer where most of its top has nothing. A part of something bigger is left out.</summary>
    /// <param name="tops">The level cells with nothing of the terrain above.</param>
    (string Layer, TileMix Mix)[] FindStanding(TmxMap source, Layer art, HashSet<int> tops, CollisionShape[][] shapes)
    {
        var found = new List<(string, TileMix)>();
        var above = tops.Where(i => i >= source.Width).Select(i => i - source.Width).ToHashSet();
        foreach (var layer in source.Layers.Where(l => l.Visible && l.MovesWithMap))
        {
            var things = above.Where(i => layer.Gids[i] != 0).ToHashSet();
            if (things.Count * 2 >= above.Count) continue;
            foreach (var start in things.Where(i => !Joins(i - 1, i)).ToArray())
            {
                var row = Enumerable.Range(start, source.Width - start % source.Width).TakeWhile(i => layer.Gids[i] != 0).ToArray();
                if (!row.All(i => things.Contains(i) && shapes[i].Length == 0 && source.TypeOf(layer.Gids[i]) == null && (i < source.Width || layer.Gids[i - source.Width] == 0))) things.ExceptWith(row);
            }
            if (things.Count == 0) continue;
            var mix = new TileMix();
            foreach (var i in above.Order()) mix.See(Top, GidAt(i), [null, At(i, 1), null, At(i, -1)]);
            found.Add((layer.Name, mix));

            bool Joins(int left, int right) => right % source.Width != 0 && layer.Gids[left] != 0;
            uint GidAt(int cell) => things.Contains(cell) ? map.Convert(source, layer.Gids[cell]) : 0;
            (uint, bool)? At(int cell, int by) => (cell % source.Width + by) is var x && (x < 0 || x >= source.Width) ? null : above.Contains(cell + by) ? (GidAt(cell + by), true) : (0, false);
        }
        return [.. found];
    }

    /// <summary>The tiles that have a role.</summary>
    public HashSet<uint> InUse => [.. flat.Values.SelectMany(c => c).Select(c => c.Gid)];

    /// <summary>The roles that a tile is known to have. A mirrored one with a stored role has the mirrored role.</summary>
    public TerrainRole[] RolesOf(uint gid) => !isStored ? [.. flat.Concat(mirrored).Where(f => f.Value.Any(c => c.Gid == gid)).Select(f => f.Key).Distinct()]
        : stored.TryGetValue(Gid.WithoutFlips(gid), out var role) && (gid & Gid.D) == 0 ? [role.Flip(Gid.FlipsOf(gid))] : [];

    /// <summary>By the plain tile.</summary>
    readonly Dictionary<uint, TerrainRole> stored = [];

    /// <summary>What goes with a cell on the other layers, in their order.</summary>
    public uint[] CompanionsOf(TerrainRole role)
    {
        // One-way collision is only at the top, so a role that wasn't seen goes with those that are alike there.
        var alike = companions.Where(c => c.Key.Open.HasFlag(Sides.Top) == role.Open.HasFlag(Sides.Top)).Select(c => c.Value).ToArray();
        return [.. Others.Select((_, i) => companions.GetValueOrDefault(role)?[i] ?? Usual(alike.Select(a => a[i])) ?? Usual(companions.Values.Select(a => a[i])) ?? 0)];

        static uint? Usual(IEnumerable<uint?> tiles) => tiles.OfType<uint>().GroupBy(t => (uint?)t).MaxBy(g => g.Count())?.Key;
    }

    public uint[] CompanionsOfSlope(uint slope)
    {
        var (tileset, id) = map.TileOf(slope);
        var hasOwn = tileset.Details.Types.ContainsKey(id);
        return [.. CompanionsOf(new(Sides.Top, 0)).Select((level, i) => slopeCompanions.GetValueOrDefault(slope)?[i] ?? (level == 0 || hasOwn ? 0 : SameShape(level, Others[i])))];

        // The tile with the type of the flat ground's collision and the shape of the slope.
        uint SameShape(uint flatTile, string layer)
        {
            var (w, h) = (map.TileWidth, map.TileHeight);
            var type = map.TypeOf(flatTile);
            var shape = TileShape.Of(ShapeOf(tileset, id)!.Points, w, h, Gid.FlipsOf(slope));
            foreach (var gid in type == null ? [] : map.GidsOfType(type, inMap: true))
                if (map.TileOf(gid) is var (set, tile) && ShapeOf(set, tile) is { } other)
                    foreach (var flips in new uint[] { 0, Gid.H, Gid.V, Gid.H | Gid.V })
                        if (TileShape.Of(other.Points, w, h, flips).IsSameAs(shape)) return gid | flips;
            throw new CliError($"{Text.Quote(layer)} has the collision of {Name}, but no tile{(type == null ? "" : $" of type {Text.Quote(type)}")} has the shape of slope {map.TileName(slope)}, {shape.Describe(w, h)}. " +
                $"Give one that shape with \"tmxcli tile --polygon\", or give {map.TileName(slope)} a type of its own");
        }
    }

    /// <summary>Whether a tile on one of the other layers is there because of this terrain.</summary>
    public bool IsCompanion(int layer, uint gid) => gid != 0 && (alsoSeen.Contains((Others[layer], gid)) || companions.Values.Concat(slopeCompanions.Values).Any(c => c[layer] == gid));

    static TileShape? ShapeOf(Tileset tileset, uint id) => TileShape.Of(tileset.Details.Element.All("tile").FirstOrDefault(t => t["id"] == $"{id}"));

    public IEnumerable<string> Describe()
    {
        yield return $"{Name}: art on {Text.Quote(Layer)}, {(Others.Length == 0 ? "no collision layer" : $"collision on {string.Join(", ", Others.Select(Text.Quote))}")}";
        foreach (var note in Notes.Concat(LeftOut)) yield return note;
    }

    /// <summary>The terrain whose roles are stored in one of the map's tilesets.</summary>
    /// <param name="name">Its name, or tileset:name when several tilesets have one of that name.</param>
    /// <param name="source">The map that shows what collision goes with it.</param>
    public static TerrainTiles Stored(TmxMap map, string name, TmxMap source, string? toLayer)
    {
        var all = map.Tilesets.SelectMany(t => WangSet.AllOf(t.Details.Element, t.Details.File).Select(s => (Tileset: t, Set: s))).ToArray();
        var hits = all.Where(s => s.Set.Terrain == name || $"{s.Tileset.Name}:{s.Set.Terrain}" == name).ToArray();
        if (hits.Length == 0)
            throw new CliError($"{map.File}: no tileset has a terrain named {Text.Quote(name)}. Terrains: {string.Join(", ", all.Select(s => Text.Quote(s.Set.Terrain)).Distinct().DefaultIfEmpty("none"))}. Store one with \"tmxcli terrain\", or paint like terrain in a map with --like");
        if (hits.Select(h => h.Tileset).Distinct().ToArray() is { Length: > 1 } several)
            throw new CliError($"several tilesets have a terrain named {Text.Quote(name)}; pass --terrain {string.Join(" or ", several.Select(t => Text.Quote($"{t.Name}:{hits[0].Set.Terrain}")))}");
        if (hits.FirstOrDefault(h => !h.Set.HasRoles).Set is { } other)
            throw new CliError($"terrain set {Text.Quote(other.Name)} was made in Tiled with other rules than \"tmxcli terrain\" uses, so its tiles have no roles. Store them under another name with \"tmxcli terrain\", or use --like");

        var tileset = hits[0].Tileset;
        var terrain = hits[0].Set.Terrain;
        var file = Path.GetFileName(tileset.Details.File);
        var result = new TerrainTiles(map, $"terrain {Text.Quote(terrain)}", true, role => role.StartsWith("under a slope", StringComparison.Ordinal) ? "The cell below a slope with a tile of its own there needs terrain on all sides: draw more of it around that cell" : $"Give a tile of {file} that role with \"tmxcli terrain --name {Text.Quote(terrain)} --role <id>={role}\"");
        var weights = tileset.Details.Element.All("tile").Where(t => t["probability"] != null).ToDictionary(t => uint.Parse(t["id"]!), t => Num.Parse(t["probability"]!));
        TileChoice Choice(uint id) => new(map.GidOf(tileset, id), weights.GetValueOrDefault(id, 1));

        foreach (var (id, wangId) in hits.Where(h => !h.Set.IsSlopes).SelectMany(h => h.Set.Tiles))
        {
            result.members.Add(map.GidOf(tileset, id));
            if (TerrainRole.Of(wangId, 1) is { } role) Add(result.flat, result.stored[map.GidOf(tileset, id)] = role, Choice(id));
        }
        // As in Tiled, a mirrored tile has the mirrored role. It is used where no plain one has that.
        var allowed = hits[0].Set.Flips.Where(f => f != 0).ToArray();
        result.AddMirrored((_, flips) => allowed.Contains(flips), $"which {file} allows", addMembers: false);
        var slopes = hits.Where(h => h.Set.IsSlopes).SelectMany(h => h.Set.Tiles).ToArray();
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
        foreach (var (tile, above) in hits.Where(h => h.Set.IsSlopes).SelectMany(h => h.Set.Under))
            foreach (var slope in above.Select(s => map.GidOf(tileset, s)))
            {
                var choice = Choice(Gid.WithoutFlips(tile));
                Add(result.under, slope, choice with { Gid = choice.Gid | Gid.FlipsOf(tile) });
                if (result.Slopes.ContainsKey(slope | Gid.H)) Add(result.under, slope | Gid.H, choice with { Gid = choice.Gid | (Gid.FlipsOf(tile) ^ Gid.H) });
            }

        HashSet<int>? withoutRole = null;
        // The layer that has most of it, and the cells there.
        var same = source.Tilesets.FirstOrDefault(t => t.Key == tileset.Key) ?? source.Tilesets.FirstOrDefault(tileset.IsCopyOf);
        var used = source.Layers.Select(l => (Layer: l, Cells: same == null ? [] : Enumerable.Range(0, l.Gids.Length).Where(i => IdAt(l, i) is { } id && result.members.Contains(map.GidOf(tileset, id))).ToArray()))
            .Where(l => l.Cells.Length > 0).OrderByDescending(l => l.Cells.Length).ToArray();
        result.Layer = toLayer ?? (used.Length > 0 ? used[0].Layer.Name : map.Layers is [var only] ? only.Name : throw new CliError($"{source.File} has no {result.Name} yet, which would show the layer it goes on; pass --to-layer <name>. Layers: {string.Join(", ", map.Layers.Select(l => Text.Quote(l.Name)))}"));
        var (art, cells) = used.FirstOrDefault();
        if (art == null)
        {
            if (!result.members.Any(g => map.TypeOf(g) != null))
                result.Notes.Add($"nothing shows which collision goes with it, so none was painted: this is the first of it in {source.File}. Pass --from <map.tmx> with a map that has it and its collision");
            return result;
        }
        result.LearnCompanions(source, art, [.. cells.SelectMany(i => result.RolesOf(map.GidOf(tileset, IdAt(art, i)!.Value) | Gid.FlipsOf(art.Gids[i])).Select(r => (i, r)))],
            [.. cells.Select(i => (Cell: i, Slope: result.SlopeOf(map.GidOf(tileset, IdAt(art, i)!.Value) | Gid.FlipsOf(art.Gids[i])))).Where(c => c.Slope != 0)]);

        var gids = new uint[art.Gids.Length];
        foreach (var i in cells) gids[i] = map.GidOf(tileset, IdAt(art, i)!.Value) | Gid.FlipsOf(art.Gids[i]);
        var field = new TerrainField(source.Width, source.Height, [.. gids.Select(g => g != 0)], [.. gids.Select(result.SlopeOf)], result);
        // A tile that isn't in its place, such as a top one inside, was left there by mistake.
        var given = result.flat.Where(f => f.Value.Any(c => weights.ContainsKey(map.TileOf(c.Gid).Id))).Select(f => f.Key).ToHashSet();
        var level = cells.Where(i => field.Slopes[i] == 0).ToArray();
        foreach (var i in level)
            if (field.NeedAt(i) is { Slope: 0 } need && !given.Contains(need.Role) && result.RolesOf(gids[i]).Contains(need.Role)) result.mix.See(need.Role, gids[i], Beside(field, gids, i));
        result.MirrorMix();
        result.Standing = new(() => result.FindStanding(source, art, [.. level.Where(i => field.NeedAt(i).Role.Open.HasFlag(Sides.Top))], OpenCells.ShapesOf(source)));
        result.WithoutRole = [.. FindWithoutRole().GroupBy(i => (Gid: art.Gids[i], Role: TerrainRole.From(d => field.Next(i, d) is not { } next || field.Ground[next] || FindWithoutRole().Contains(next)))).Select(g => (g.Key.Gid, g.Key.Role, g.Count()))];
        return result;

        // The terrain beside them goes on toward them, on two sides or more.
        HashSet<int> FindWithoutRole() => withoutRole ??= [.. Enumerable.Range(0, gids.Length).Where(i => art.Gids[i] != 0 && !field.Ground[i]
            && new[] { 0, 2, 4, 6 }.Where(d => field.Next(i, d) is { } next && field.Ground[next]).ToArray() is { Length: > 1 } sides && sides.All(d => result.RolesOf(gids[field.Next(i, d)!.Value]).Any(r => r.Reaches((d + 4) % 8))))];

        uint? IdAt(Layer layer, int cell) => layer.Gids[cell] is not 0 and var gid && source.TileOf(gid) is var (t, id) && t == same ? id : null;
    }

    /// <summary>The terrain that is in boxes of a map.</summary>
    /// <param name="more">Boxes with the same terrain that give only the roles that it lacks.</param>
    /// <param name="layer">The layer its art is on, or null to find it.</param>
    public static TerrainTiles Learned(TmxMap map, TmxMap source, CellBox[] boxes, (CellBox Box, string Layer)[] more, string? layer, string? toLayer)
    {
        var result = new TerrainTiles(map, "the terrain in the example", false, role => $"Add a --like box around terrain that has {role}");
        var examples = boxes.Select(b => TerrainExample.In(source, b, layer)).ToArray();
        if (toLayer == null && examples.Select(e => e.Layer.Name).Distinct().Count() > 1)
            throw new CliError($"the examples are on different layers, {string.Join(" and ", examples.Select(e => Text.Quote(e.Layer.Name)).Distinct())}; pass --to-layer <name>, the layer to paint on, or --layer <name>, the one the examples are on");
        result.Layer = toLayer ?? examples[0].Layer.Name;
        examples = [.. examples, .. more.Select(m => TerrainExample.In(source, m.Box, m.Layer))];

        var shapes = OpenCells.ShapesOf(source);
        var open = new OpenCells(shapes);
        var all = examples.SelectMany(e => e.Cells.Select(i => e.Layer.Gids[i])).ToHashSet();
        var sloped = examples.SelectMany(e => e.Cells.Where(i => shapes[i].Any(s => TileShape.Of(s.Points, map.TileWidth, map.TileHeight).IsSlope)).Select(i => e.Layer.Gids[i])).ToHashSet();
        var edges = examples.Select(e => e.Layer).Distinct().ToDictionary(l => l, l => Edges(l, all));
        for (var e = 0; e < examples.Length; e++)
        {
            var (art, cells, around) = examples[e];
            // The box can also have other terrain that this one touches, such as the floor below a hill.
            var kinds = edges[art].Kinds(cells);
            var own = e < boxes.Length ? kinds[0] : kinds.FirstOrDefault(k => k.Any(i => result.edgeTiles.Contains(art.Gids[i]))) ?? throw new CliError($"{more[e - boxes.Length].Box} has other terrain");
            own.ExceptWith(ThingsOn(own));
            examples[e] = (art, own, around);
            if (e >= boxes.Length) continue;
            result.edgeTiles.UnionWith(edges[art].EdgeTiles(own));
            if (kinds.Count > 1)
                result.LeftOut.Add($"left out of --like {boxes[e]}, since it is terrain of another kind: {string.Join("; ", kinds.Where(k => k != own).Select(k => $"{string.Join(", ", k.GroupBy(i => art.Gids[i]).OrderByDescending(g => g.Count()).Take(3).Select(g => source.TileName(g.Key)))} at {CellList.Bounds(source.Width, [.. k])}"))}. If you mean one of those, give a --like box with little else in it");
        }
        if (more.Length == 0)
        {
            result.AsBlocks = (shape, tiles, join) => TerrainBlocks.Lines(map, source, boxes.Concat(result.Places.Value.Select(p => p.Box)), result.edgeTiles, result.Layer, shape, tiles, join);
            result.With = places =>
            {
                var all = Learned(map, source, boxes, places, layer, toLayer);
                all.AsBlocks = result.AsBlocks;
                return all;
            };
            result.Places = new(() => [.. source.Layers.Where(l => l.Visible && l.MovesWithMap).SelectMany(l => TerrainExample.Places(source, l, all, result.edgeTiles, [.. examples.Where(e => e.Layer == l).SelectMany(e => e.Cells)]).Select(b => (b, l.Name)))]);
        }
        var known = examples.SelectMany(e => e.Cells.Select(i => e.Layer.Gids[i])).ToHashSet();
        edges = edges.Keys.ToDictionary(l => l, l => Edges(l, known));
        foreach (var (art, cells, _) in examples[..boxes.Length]) result.Seams.AddRange(cells.Where(i => edges[art].IsSeam(i)));
        foreach (var (art, cells, _) in examples)
            foreach (var i in cells)
            {
                var gid = map.Convert(source, art.Gids[i]);
                result.members.Add(gid);
                var slope = shapes[i].Select(s => TileShape.Of(s.Points, map.TileWidth, map.TileHeight)).Where(s => s.IsSlope).Select(s => new SlopeTile(s, map.TileWidth, map.TileHeight)).FirstOrDefault(s => s.Surface != null);
                if (slope == null) continue;
                result.Slopes.TryAdd(gid, slope);
                result.slopeWeights[gid] = result.slopeWeights.GetValueOrDefault(gid) + 1;
            }

        for (var e = 0; e < examples.Length; e++)
        {
            var (art, cells, _) = examples[e];
            var given = e < boxes.Length ? [] : result.flat.Keys.ToHashSet();
            uint[] gids = [.. art.Gids.Select(g => known.Contains(g) ? map.Convert(source, g) : 0)];
            var field = new TerrainField(source.Width, source.Height, [.. gids.Select(result.Has)], [.. gids.Select(result.SlopeOf)], result);
            var level = cells.Where(i => field.Slopes[i] == 0).ToList();
            foreach (var i in level.Where(i => field.Next(i, 0) is { } top && field.Slopes[top] != 0)) if (field.NeedAt(i).Role == default) Add(result.under, field.Slopes[field.Next(i, 0)!.Value], new(gids[i], 1, [field.Around(i)]));
            var samples = level.Select(i => (Cell: i, field.NeedAt(i).Role)).ToList();
            var otherKind = result.LearnCompanions(source, art, samples, [.. cells.Where(i => field.Slopes[i] != 0).Select(i => (i, field.Slopes[i]))]);
            // Art goes with its collision, so water beside solid ground doesn't give it tiles that the ground has too.
            var own = samples.Where(s => !otherKind.Contains(s.Cell) && !edges[art].IsSeam(s.Cell)).Select(s => s.Role).ToHashSet();
            // Where a later layer has the same terrain in front, a tile that doesn't fit isn't seen. So it only gives roles that nothing else has.
            var covers = source.Layers.SkipWhile(l => l != art).Skip(1).Where(l => l.Visible && l.MovesWithMap).ToArray();
            foreach (var (i, role) in samples)
                foreach (var side in new[] { 0, 2, 4, 6 })
                    if (!role.Reaches(side) && field.Next(i, side) is { } next && open.IsOpen(art.Gids, next)) result.tilesInAir.Add((gids[i], side));
            var isCovered = samples.ToLookup(s => covers.Any(l => all.Contains(l.Gids[s.Cell])));
            var inSight = isCovered[false].Where(s => !edges[art].IsSeam(s.Cell)).Select(s => s.Role).ToHashSet();
            foreach (var (i, role) in isCovered[false].Concat(isCovered[true].Where(s => !inSight.Contains(s.Role) && !edges[art].ShowsEdge(s.Cell))))
                if (field.Next(i, 0) is not { } top || field.Slopes[top] == 0 || role != default)
                {
                    // A tile with an edge where the terrain goes on begins another block there. Its place isn't its role.
                    if (given.Contains(role) || edges[art].IsSeam(i)) continue;
                    foreach (var side in new[] { 0, 2, 4, 6 })
                    {
                        if (role.Reaches(side) || field.Next(i, side) is not { } next) continue;
                        (art.Gids[next] == 0 ? result.seenOpen : result.seenAgainst).Add((role, side));
                        if (open.IsOpen(art.Gids, next)) result.inAir.Add((role, side));
                    }
                    if (otherKind.Contains(i) && own.Contains(role)) continue;
                    Add(result.flat, role, new(gids[i], 1, [field.Around(i)]));
                    result.mix.See(role, gids[i], Beside(field, gids, i));
                }
        }
        result.AddMirroredAsIn(new MirroredEdges(source, [.. examples.Select(e => e.Layer).Distinct()], shapes), known.ToDictionary(g => g, g => map.Convert(source, g)));
        result.MirrorMix();
        result.Standing = new(() => [.. examples[..boxes.Length].GroupBy(e => e.Layer).SelectMany(e =>
        {
            var cells = e.SelectMany(x => x.Cells).ToHashSet();
            return result.FindStanding(source, e.Key, [.. cells.Where(i => i >= source.Width && !cells.Contains(i - source.Width) && !shapes[i].Any(s => TileShape.Of(s.Points, map.TileWidth, map.TileHeight).IsSlope))], shapes);
        }).DistinctBy(s => s.Layer)]);
        return result;

        // What stands on the terrain without collision, such as a flower on some of its solid ground. Where most of the top is so, it is the terrain's own.
        HashSet<int> ThingsOn(HashSet<int> cells)
        {
            var tops = cells.Where(i => !cells.Contains(i - source.Width)).ToArray();
            var things = tops.Select(i => Enumerable.Range(0, source.Height).Select(n => i + n * source.Width).TakeWhile(c => cells.Contains(c) && shapes[c].Length == 0).ToArray()).Where(c => c.Length > 0 && cells.Contains(c[^1] + source.Width)).ToArray();
            return tops.Count(i => shapes[i].Length > 0) * 2 > tops.Length ? [.. things.SelectMany(c => c)] : [];
        }

        TerrainEdges Edges(Layer l, HashSet<uint> tiles) => new(source, l, tiles, [.. examples.Where(e => e.Layer == l).SelectMany(e => e.Around)], sloped);
    }

    /// <summary>Finds the layers with collision for the art, and what they have most often where each role and slope is.</summary>
    /// <returns>The cells below a top that has another kind of collision than the one used.</returns>
    HashSet<int> LearnCompanions(TmxMap source, Layer art, IReadOnlyCollection<(int Cell, TerrainRole Role)> level, IReadOnlyCollection<(int Cell, uint Slope)> slopes)
    {
        int[] cells = [.. level.Select(s => s.Cell), .. slopes.Select(s => s.Cell)];
        // Collision is on most of the terrain, or on most of its top when it is one-way. A ladder isn't.
        int[] tops = [.. level.Where(s => s.Role.Open.HasFlag(Sides.Top)).Select(s => s.Cell)];
        var layers = source.Layers.Where(l => l != art && l.Name != Layer && (!l.Visible || cells.All(i => l.Gids[i] == 0 || source.TypeOf(l.Gids[i]) != null))
            && new[] { cells, tops }.Any(part => part.Length > 0 && part.Count(i => l.Gids[i] != 0) * 2 > part.Length)).ToArray();
        // The same art can be solid ground in one place and a one-way platform in another, which its top cell tells. Only the most common kind is used.
        var all = cells.ToHashSet();
        var top = cells.ToDictionary(i => i, TopOf);
        foreach (var layer in layers)
        {
            foreach (var gid in top.Values.Select(i => layer.Gids[i]).Where(g => g != 0)) alsoSeen.Add((layer.Name, map.Convert(source, gid)));
            var types = top.Values.Distinct().GroupBy(i => TypeOn(layer, i)).OrderByDescending(g => g.Count()).ToArray();
            if (!kinds.TryAdd(layer.Name, types[0].Key)) continue;
            if (types.Skip(1).Select(t => t.Key).OfType<string>().ToArray() is { Length: > 0 } others)
                Notes.Add($"it gets {types[0].Key ?? "no collision"} on {Text.Quote(layer.Name)}, its most common; elsewhere it has {string.Join(", ", others)}, for which you paint with --like around such a place");
        }
        var byRole = level.GroupBy(s => s.Role).ToDictionary(g => g.Key, g => On(g.Select(s => s.Cell)));
        var bySlope = slopes.GroupBy(s => s.Slope).ToDictionary(g => g.Key, g => On(g.Select(s => s.Cell)));
        foreach (var (l, layer) in layers.Index())
        {
            if (kinds[layer.Name] == null) continue;
            // By the open sides, those below the top that mostly have nothing on this layer. What one of them has belongs to other terrain there.
            var bare = level.Where(s => !s.Role.Open.HasFlag(Sides.Top) && TypeOn(layer, top[s.Cell]) == kinds[layer.Name]).GroupBy(s => s.Role.Open)
                .ToDictionary(g => g.Key, g => g.Count(s => layer.Gids[s.Cell] != 0) * 2 < g.Count());
            // Collision that is along the walls can be in the corners inside too.
            if (bare.Where(b => b.Key is Sides.Left or Sides.Right).ToArray() is { Length: > 0 } walls && walls.All(w => !w.Value)) bare.Remove(Sides.None);
            foreach (var (role, tiles) in byRole)
                if (bare.GetValueOrDefault(role.Open)) tiles[l] = 0;
        }
        // A later example can have a layer that the first doesn't.
        var added = Enumerable.Range(0, layers.Length).Where(l => !Others.Contains(layers[l].Name) && byRole.Values.Concat(bySlope.Values).Any(c => c[l] is not (null or 0))).Select(l => layers[l].Name).ToArray();
        foreach (var known in companions.Values.Concat(slopeCompanions.Values)) known.AddRange(added.Select(_ => (uint?)null));
        Others = [.. Others, .. added];
        foreach (var (role, tiles) in byRole) Merge(companions, role, tiles);
        foreach (var (slope, tiles) in bySlope) Merge(slopeCompanions, slope, tiles);
        return [.. cells.Where(i => layers.Any(l => TypeOn(l, top[i]) != kinds[l.Name]))];

        int TopOf(int cell)
        {
            while (all.Contains(cell - source.Width)) cell -= source.Width;
            return cell;
        }

        string? TypeOn(Layer layer, int cell) => layer.Gids[cell] is not 0 and var gid ? source.TypeOf(gid) ?? source.TileName(gid) : null;

        // Null where the cells are all of another kind.
        uint?[] On(IEnumerable<int> at) => [.. layers.Select(l => at.Where(i => TypeOn(l, top[i]) == kinds[l.Name]).Select(i => (uint?)l.Gids[i]).GroupBy(g => g).MaxBy(g => g.Count())?.Key is { } gid ? map.Convert(source, gid) : (uint?)null)];

        // What an earlier example told stays.
        void Merge<T>(Dictionary<T, List<uint?>> known, T key, uint?[] tiles) where T : notnull
        {
            if (!known.TryGetValue(key, out var list)) known[key] = list = [.. Others.Select(_ => (uint?)null)];
            for (var o = 0; o < Others.Length; o++)
                if (Array.FindIndex(layers, l => l.Name == Others[o]) is >= 0 and var at) list[o] ??= tiles[at];
        }
    }

    /// <summary>Uses mirrored tiles as the map with the example does, or as their tilesets allow. Left and right mostly look alike, so one mirrored edge
    /// shows that all can be. Most tiles look wrong upside down, such as grass, so each has to be shown that way itself.</summary>
    /// <param name="tiles">The example's tiles, as they are in its map and in this one.</param>
    void AddMirroredAsIn(MirroredEdges edges, Dictionary<uint, uint> tiles)
    {
        var allowing = tiles.Values.Select(g => map.TileOf(g).Tileset).Distinct().Where(t => WangSet.FlipsOf(t.Details.Element) != 0).Select(t => Path.GetFileName(t.Details.File)).ToArray();
        var across = edges.With(Gid.H).Values.FirstOrDefault();
        var upsideDown = edges.With(Gid.V).Where(e => tiles.ContainsKey(e.Key)).ToDictionary(e => tiles[e.Key], e => e.Value);
        string?[] places = [across, upsideDown.Values.FirstOrDefault()];
        string[] reasons = [.. allowing.Select(f => $"which {f} allows"), .. places.Any(p => p != null) ? [$"as the map has {string.Join(" and ", places.OfType<string>())}"] : Array.Empty<string>()];
        AddMirrored((gid, flips) =>
        {
            var allowed = WangSet.FlipsOf(map.TileOf(gid).Tileset.Details.Element) | (across != null ? Gid.H : 0) | (upsideDown.ContainsKey(gid) ? Gid.V : 0);
            return (flips & ~allowed) == 0;
        }, string.Join(", ", reasons), addMembers: true);
    }

    /// <summary>Gives the roles without a tile the mirrored tiles of the mirrored role. With fewer flips first.</summary>
    /// <param name="addMembers">Whether the mirrored tiles have to be made known as this terrain.</param>
    void AddMirrored(Func<uint, uint, bool> isAllowed, string reason, bool addMembers)
    {
        MirrorReason = reason;
        foreach (var flip in Gid.Mirrored.Skip(1))
        {
            var had = mirrored.Keys.ToHashSet();
            foreach (var (role, choices) in flat)
                foreach (var choice in choices)
                {
                    // A tile that is mirrored in the example is one of its own.
                    if (Gid.FlipsOf(choice.Gid) != 0 || had.Contains(role.Flip(flip)) || role.Flip(flip) == role || !isAllowed(choice.Gid, flip)) continue;
                    var gid = choice.Gid | flip;
                    if (addMembers) members.Add(gid);
                    Add(mirrored, role.Flip(flip), new(gid, choice.Weight, choice.Around == null ? null : [.. choice.Around.Select(a => MirroredAround(a, flip))]));
                }
        }

        static int[] MirroredAround(int[] around, uint flip) => [.. WangSet.Flip(around, flip).Select(a => a < 0 ? a : new TerrainRole((Sides)(a & 15), a >> 4).Flip(flip) is var role ? (int)role.Open + (role.Inner << 4) : 0)];
    }

    static void Add<T>(Dictionary<T, List<TileChoice>> lists, T key, TileChoice choice) where T : notnull
    {
        if (!lists.TryGetValue(key, out var list)) lists[key] = list = [];
        var at = list.FindIndex(c => c.Gid == choice.Gid);
        if (at < 0) list.Add(choice); else list[at] = choice with { Weight = list[at].Weight + choice.Weight, Around = choice.Around == null ? null : [.. list[at].Around!, .. choice.Around] };
    }
}

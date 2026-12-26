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

    TerrainTiles(TmxMap map, string name, bool isStored, Func<string, string> remedy) => (this.map, Name, this.isStored, Remedy) = (map, name, isStored, remedy);

    public bool Has(uint gid) => gid != 0 && members.Contains(isStored ? Gid.WithoutFlips(gid) : gid);
    public bool HasUnder(uint slope) => under.ContainsKey(slope);
    public bool IsUnclear(TerrainRole role, int side) => seenAgainst.Contains((role, side)) && !seenOpen.Contains((role, side));
    bool HasInnerCorners => flat.Keys.Any(r => r.Inner != 0);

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
    public IReadOnlyList<TileChoice> For(TerrainNeed need, out bool withoutCorner)
    {
        withoutCorner = false;
        if (need.Slope != 0)
        {
            var below = under[need.Slope];
            if (need.Role == default) return below;
            // Where the plain inside goes below the slope, any other role can too.
            if (!below.All(b => flat.GetValueOrDefault(default, []).Any(f => f.Gid == b.Gid))) return [];
        }
        if (flat.TryGetValue(need.Role, out var found)) return found;
        withoutCorner = need.Role.Inner != 0 && !HasInnerCorners;
        return withoutCorner ? flat.GetValueOrDefault(need.Role with { Inner = 0 }, []) : [];
    }

    /// <summary>The roles that a tile is known to have. A flipped one with a stored role has none.</summary>
    public TerrainRole[] RolesOf(uint gid) => [.. flat.Where(f => f.Value.Any(c => c.Gid == gid)).Select(f => f.Key)];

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
        foreach (var note in Notes) yield return note;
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
        var result = new TerrainTiles(map, $"terrain {Text.Quote(terrain)}", true, role => $"Give a tile of {file} that role with \"tmxcli terrain --name {Text.Quote(terrain)} --role <id>={role}\"");
        var weights = tileset.Details.Element.All("tile").Where(t => t["probability"] != null).ToDictionary(t => uint.Parse(t["id"]!), t => Num.Parse(t["probability"]!));
        TileChoice Choice(uint id) => new(map.GidOf(tileset, id), weights.GetValueOrDefault(id, 1));

        var roles = new Dictionary<uint, TerrainRole>();
        foreach (var (id, wangId) in hits.Where(h => !h.Set.IsSlopes).SelectMany(h => h.Set.Tiles))
        {
            result.members.Add(map.GidOf(tileset, id));
            if (TerrainRole.Of(wangId, 1) is { } role) Add(result.flat, roles[id] = role, Choice(id));
        }
        var slopes = hits.Where(h => h.Set.IsSlopes).SelectMany(h => h.Set.Tiles).ToArray();
        foreach (var (id, wangId) in slopes)
        {
            var choice = Choice(id);
            result.members.Add(choice.Gid);
            if (wangId[WangSet.Top] > 1)
            {
                foreach (var above in slopes.Where(s => s.Value[WangSet.Bottom] == wangId[WangSet.Top])) Add(result.under, map.GidOf(tileset, above.Key), choice);
                continue;
            }
            if (ShapeOf(tileset, id) is not { IsSlope: true } shape)
                throw new CliError($"slope {tileset.Name}:{id} of {Text.Quote(terrain)} has no sloped collision shape any more; give it one with \"tmxcli tile --id {id} --polygon\", or take it out with \"tmxcli terrain --remove {id}\"");
            result.Slopes[choice.Gid] = new(shape, map.TileWidth, map.TileHeight);
            result.slopeWeights[choice.Gid] = choice.Weight;
        }

        // The layer that has most of it, and the cells there.
        var same = source.Tilesets.FirstOrDefault(t => t.Key == tileset.Key) ?? source.Tilesets.FirstOrDefault(tileset.IsCopyOf);
        var used = source.Layers.Select(l => (Layer: l, Cells: same == null ? [] : Enumerable.Range(0, l.Gids.Length).Where(i => IdAt(l, i) is { } id && result.members.Contains(map.GidOf(tileset, id))).ToArray()))
            .Where(l => l.Cells.Length > 0).OrderByDescending(l => l.Cells.Length).ToArray();
        result.Layer = toLayer ?? (used.Length > 0 ? used[0].Layer.Name : throw new CliError($"{source.File} has no {result.Name} yet, which would show the layer it goes on; pass --to-layer <name>. Layers: {string.Join(", ", map.Layers.Select(l => Text.Quote(l.Name)))}"));
        var (art, cells) = used.FirstOrDefault();
        if (art == null)
        {
            if (!result.members.Any(g => map.TypeOf(g) != null))
                result.Notes.Add($"nothing shows which collision goes with it, so none was painted: this is the first of it in {source.File}. Pass --from <map.tmx> with a map that has it and its collision");
            return result;
        }
        result.LearnCompanions(source, art, [.. cells.Where(i => roles.ContainsKey(IdAt(art, i)!.Value)).Select(i => (i, roles[IdAt(art, i)!.Value]))],
            [.. cells.Select(i => (Cell: i, Slope: result.SlopeOf(map.GidOf(tileset, IdAt(art, i)!.Value) | Gid.FlipsOf(art.Gids[i])))).Where(c => c.Slope != 0)]);
        return result;

        uint? IdAt(Layer layer, int cell) => layer.Gids[cell] is not 0 and var gid && source.TileOf(gid) is var (t, id) && t == same ? id : null;
    }

    /// <summary>The terrain that is in boxes of a map.</summary>
    /// <param name="layer">The layer its art is on, or null to find it.</param>
    public static TerrainTiles Learned(TmxMap map, TmxMap source, CellBox[] boxes, string? layer, string? toLayer)
    {
        var result = new TerrainTiles(map, "the terrain in the example", false, role => $"Add a --like box around terrain that has {role}");
        var examples = boxes.Select(b => TerrainIn(source, b, layer)).ToArray();
        if (toLayer == null && examples.Select(e => e.Layer.Name).Distinct().Count() > 1)
            throw new CliError($"the examples are on different layers, {string.Join(" and ", examples.Select(e => Text.Quote(e.Layer.Name)).Distinct())}; pass --to-layer <name>, the layer to paint on, or --layer <name>, the one the examples are on");
        result.Layer = toLayer ?? examples[0].Layer.Name;

        var shapes = new Collision(source, CollisionRule.For(source.File, null).Engine, []).Of(source.Layers.Select(l => new CollisionLayer(l, false)));
        var known = examples.SelectMany(e => e.Cells.Select(i => e.Layer.Gids[i])).ToHashSet();
        foreach (var (art, cells) in examples)
            foreach (var i in cells)
            {
                var gid = map.Convert(source, art.Gids[i]);
                result.members.Add(gid);
                var slope = shapes[i].Select(s => TileShape.Of(s.Points, map.TileWidth, map.TileHeight)).Where(s => s.IsSlope).Select(s => new SlopeTile(s, map.TileWidth, map.TileHeight)).FirstOrDefault(s => s.Surface != null);
                if (slope == null) continue;
                result.Slopes.TryAdd(gid, slope);
                result.slopeWeights[gid] = result.slopeWeights.GetValueOrDefault(gid) + 1;
            }

        foreach (var (art, cells) in examples)
        {
            uint[] gids = [.. art.Gids.Select(g => known.Contains(g) ? map.Convert(source, g) : 0)];
            var field = new TerrainField(source.Width, source.Height, [.. gids.Select(result.Has)], [.. gids.Select(result.SlopeOf)], result);
            var level = cells.Where(i => field.Slopes[i] == 0).ToList();
            foreach (var i in level.Where(i => field.Next(i, 0) is { } top && field.Slopes[top] != 0)) if (field.NeedAt(i).Role == default) Add(result.under, field.Slopes[field.Next(i, 0)!.Value], new(gids[i], 1, [field.Around(i)]));
            var samples = level.Select(i => (Cell: i, field.NeedAt(i).Role)).ToList();
            var otherKind = result.LearnCompanions(source, art, samples, [.. cells.Where(i => field.Slopes[i] != 0).Select(i => (i, field.Slopes[i]))]);
            // Art goes with its collision, so water beside solid ground doesn't give it tiles that the ground has too.
            var own = samples.Where(s => !otherKind.Contains(s.Cell)).Select(s => s.Role).ToHashSet();
            foreach (var (i, role) in samples)
                if (field.Next(i, 0) is not { } top || field.Slopes[top] == 0 || role != default)
                {
                    foreach (var side in new[] { 0, 2, 4, 6 })
                        if (!role.Reaches(side) && field.Next(i, side) is { } next) (art.Gids[next] == 0 ? result.seenOpen : result.seenAgainst).Add((role, side));
                    if (!otherKind.Contains(i) || !own.Contains(role)) Add(result.flat, role, new(gids[i], 1, [field.Around(i)]));
                }
        }
        return result;
    }

    /// <summary>The terrain in a box: the biggest connected piece of what differs from the tiles around it.</summary>
    static (Layer Layer, HashSet<int> Cells) TerrainIn(TmxMap source, CellBox box, string? layer)
    {
        var found = (layer != null ? [source.FindLayer(layer)] : source.Layers.Where(l => l.Visible && l.MovesWithMap)).Select(l => (Layer: l, Cells: Piece(l))).Where(l => l.Cells.Count > 0)
            // A visible layer with only typed tiles is more likely collision than art.
            .OrderBy(l => l.Cells.All(i => source.TypeOf(l.Layer.Gids[i]) != null)).ThenByDescending(l => l.Cells.Count).FirstOrDefault();
        return found.Layer != null ? found : throw new CliError($"--like {box}: {(layer == null ? "no layer" : Text.Quote(layer))} has terrain there that ends inside the box or beside it. Put the box around a whole hill, platform, pond or patch, with a cell of what is around it");

        HashSet<int> Piece(Layer l)
        {
            var sides = BlockPainter.Around.Select(a => BlockPainter.CellsOf(box).Select(c => (X: c.X + a.X, Y: c.Y + a.Y))
                .Where(c => (c.X < box.Left || c.Y < box.Top || c.X >= box.Right || c.Y >= box.Bottom) && c.X >= 0 && c.Y >= 0 && c.X < source.Width && c.Y < source.Height).Select(c => l.Gids[c.Y * source.Width + c.X]).ToHashSet()).Where(s => s.Count > 0).ToArray();
            var inside = BlockPainter.CellsOf(box).Select(c => c.Y * source.Width + c.X).ToHashSet();
            // On a layer with gaps, terrain ends at the gaps. On one that is filled, it ends at the ground that is on most sides of the box.
            var outside = inside.Any(i => l.Gids[i] == 0) || sides.Any(s => s.Contains(0)) ? [0]
                : sides.SelectMany(s => s).Distinct().Where(g => sides.Count(s => s.Contains(g)) >= Math.Min(3, sides.Length)).ToHashSet();
            var best = new HashSet<int>();
            var rest = outside.Count == 0 ? [] : inside.Where(i => !outside.Contains(l.Gids[i])).ToHashSet();
            while (rest.Count > 0)
            {
                var piece = new List<int> { rest.First() };
                rest.Remove(piece[0]);
                for (var n = 0; n < piece.Count; n++)
                    foreach (var next in new[] { piece[n] - 1, piece[n] + 1, piece[n] - source.Width, piece[n] + source.Width })
                        if ((next / source.Width == piece[n] / source.Width || next % source.Width == piece[n] % source.Width) && rest.Remove(next)) piece.Add(next);
                if (piece.Count > best.Count) best = [.. piece];
            }
            return best;
        }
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

    static void Add<T>(Dictionary<T, List<TileChoice>> lists, T key, TileChoice choice) where T : notnull
    {
        if (!lists.TryGetValue(key, out var list)) lists[key] = list = [];
        var at = list.FindIndex(c => c.Gid == choice.Gid);
        if (at < 0) list.Add(choice); else list[at] = choice with { Weight = list[at].Weight + choice.Weight, Around = choice.Around == null ? null : [.. list[at].Around!, .. choice.Around] };
    }
}

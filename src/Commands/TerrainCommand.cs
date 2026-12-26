namespace TmxCli.Commands;

static class TerrainCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("terrain", argv, 2, "name id box from layer fill role remove", "find-under", least: 1);
        var file = new TsxFile(args.Positional[0]);
        if (args.Positional.Count == 1) return List(file, args);
        new TsxEditor(file).CheckOutput(args.Positional[1]);
        var name = args.Require("name");
        if (name == "" || name.EndsWith(" slopes", StringComparison.Ordinal)) throw new CliError("--name takes the terrain's name, such as Grass; its slopes go in a set named \"Grass slopes\" by themselves");
        var editor = new TerrainEditor(file, name);
        var asked = file.ParseIds(args);
        var given = (args.GetAll("role") ?? []).Select(r => ParseRole(file, r)).ToArray();
        var removed = (args.GetAll("remove") ?? []).Select(file.ParseId).ToArray();
        var find = args.Has("find-under");
        if (asked.Length + given.Length + removed.Length == 0 && !find) throw new CliError("give the terrain's tiles with --box or --id to get roles suggested, set them with --role, or find those below the slopes with --find-under");
        if (asked.Length == 0 && (args.Has("from") || (args.Has("fill") && !find))) throw new CliError("--from and --fill are for suggesting roles; name the tiles with --box or --id");
        if (args.Has("layer") && !args.Has("from")) throw new CliError("--layer needs --from <map.tmx>");
        if (given.SelectMany(g => g.Tiles).Concat(removed).GroupBy(i => i).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new CliError($"tile {Gid.TileText(twice.Key)} is given two roles");
        // A tile has one role stored, which the mirrored one has mirrored. So both can be given only if they agree, or for different slopes.
        (uint Id, string Role)[] each = [.. given.SelectMany(g => g.Tiles.Select(id => (id, g.Role))), .. removed.Select(id => (id, ""))];
        foreach (var (at, one) in each.Index())
            foreach (var other in each[(at + 1)..].Where(o => Gid.WithoutFlips(o.Id) == Gid.WithoutFlips(one.Id)))
                if (PlainRole(one) != PlainRole(other) || (IsUnder(one.Role) && SlopesIn(one.Role).Intersect(SlopesIn(other.Role)).Any()))
                    throw new CliError($"tile {Gid.WithoutFlips(one.Id)} is given two roles, {Said(one)} and {Said(other)}. Tiled stores one for both, which the mirrored tile has mirrored");

        var flips = editor.Flips;
        var output = new List<string>();
        var byHand = given.SelectMany(g => g.Tiles).Concat(removed).Select(Gid.WithoutFlips).ToHashSet();
        Suggest([.. asked.Where(id => !byHand.Contains(id))]);
        foreach (var id in removed) output.Add(editor.Remove(id) ? $"{id} removed" : $"{id} wasn't in it");
        var before = editor.Under;
        // The slopes come first, so that a tile under one finds it whatever the order.
        foreach (var (tiles, role) in given.OrderBy(g => g.Role.StartsWith("under", StringComparison.Ordinal)))
            foreach (var id in tiles)
            {
                if (role == "slope") editor.PutSlope(id);
                else if (IsUnder(role)) editor.PutUnder(id, [.. SlopesIn(role)]);
                else editor.Put(id, TerrainRole.Parse(role));
                output.Add($"{Gid.TileText(id)} {editor.RoleOfTile(id)}{(Gid.FlipsOf(id) != 0 && !IsUnder(role) ? $", since {Gid.WithoutFlips(id)} is {editor.RoleOf(Gid.WithoutFlips(id))}" : "")}");
            }
        // A tileset stores which slopes have the same tiles below them, so one tile can change where the others go.
        var asUnder = given.Where(g => IsUnder(g.Role)).SelectMany(g => g.Tiles.Select(id => (Id: id, Slopes: SlopesIn(g.Role).Distinct().Order().ToArray()))).ToArray();
        foreach (var (id, slopes) in editor.Under.Select(u => (u.Key, u.Value)))
        {
            var wanted = asUnder.FirstOrDefault(u => u.Id == id).Slopes ?? before.GetValueOrDefault(id, []);
            if (slopes.Except(wanted).ToArray() is { Length: > 0 } more)
                throw new CliError($"tile {Gid.TileText(id)} would be under {string.Join(",", more)} too, since slopes that share a tile share all of them. Give each slope only tiles that are under the same slopes: --role {Gid.TileText(id)}=under:{string.Join(",", slopes)} if it fits there, or give the other tile to fewer slopes");
            if (wanted.Except(slopes).ToArray() is not { Length: > 0 } fewer) continue;
            if (asUnder.Any(u => u.Id == id)) throw new CliError($"tile {Gid.TileText(id)} can't be under {string.Join(",", wanted)}, since another --role gives {string.Join(",", fewer)} a tile that isn't under all of them, and slopes that share a tile share all of them");
            foreach (var group in fewer.GroupBy(editor.Slopes.Contains))
                output.Add($"{Gid.TileText(id)} is no longer under {string.Join(",", group)}, which {(group.Key ? $"{(group.Count() == 1 ? "has" : "have")} other tiles now" : $"{(group.Count() == 1 ? "isn't a slope" : "aren't slopes")} any more")}");
        }
        if (find)
        {
            if (editor.Slopes.Except(Shapes(editor.File, editor.Set(true)).Keys).ToArray() is { Length: > 0 } shapeless)
                throw new CliError($"--find-under needs slopes with one plain collision shape, which these don't have: {string.Join(",", shapeless)}. Give them one with \"tmxcli tile --polygon\", or take them out with --remove");
            // A tile with an edge has its place already. One that was taken for the plain inside can be one with a bit of a slope.
            uint[] free = [.. Enumerable.Range(0, (int)file.Count).Select(i => (uint)i).Where(id => !byHand.Contains(id) && editor.RoleOf(id) is null or "fill")];
            FindUnder(free, editor.Slopes is { Length: > 0 } slopes ? slopes : throw new CliError($"{Text.Quote(name)} has no slopes yet; add them with --role <ids>=slope, or name them with --box"), needsArt: true);
        }
        editor.Save(args.Positional[1]);
        if (editor.Flips != flips) output.Add("mirrored tiles are allowed in this tileset now, for all of its terrains, as with Tiled's \"Allowed Transformations\". A role without a tile gets the mirrored tile of the opposite role");

        output.Insert(0, $"{Text.Quote(name)}: {editor.Set(false)?.Tiles.Count ?? 0} tiles, {editor.Set(true)?.Tiles.Count ?? 0} slope tiles{(editor.File.Source == file.Source ? ", nothing changed" : "")}");
        output.AddRange(Missing(editor.Set(false)));
        output.AddRange(Problems(editor.File, args.Positional[1], editor.Set(false), editor.Set(true), find));
        return string.Join("\n", output);

        IEnumerable<uint> SlopesIn(string role) => role[6..].Split(',').Select(file.ParseId);

        // Gives slopes the tiles that fit below them, and returns those that are new there and how many of them aren't sure.
        (HashSet<uint> Placed, int Unsure) FindUnder(uint[] candidates, uint[] slopes, bool needsArt)
        {
            var (placed, unsure) = (new HashSet<uint>(), 0);
            if (Seams(editor.File, editor.Set(false), editor.Set(true), args.Get("fill") is { } fill ? file.ParseId(fill) : null, asked, needsArt) is not var (seams, plain)) return (placed, 0);
            var tileArt = new TilesetArt(file);
            var under = editor.Under;
            var has = slopes.ToDictionary(s => s, s => under.Where(u => u.Value.Contains(s)).Select(u => u.Key).ToArray());
            foreach (var slope in has.Where(h => h.Value.Any(t => byHand.Contains(Gid.WithoutFlips(t)))).Select(h => h.Key).ToArray()) has.Remove(slope);
            candidates = [.. candidates.Where(c => c != plain && TileShape.Of(file.Tiles.GetValueOrDefault(c)) is not { IsSlope: true } && Enumerable.Range(0, file.TileWidth).All(x => tileArt.IsVisible(c, x, 0)))];
            var old = has.Values.SelectMany(t => t).Distinct().ToDictionary(t => t, editor.RoleOfTile);
            var found = seams.Find(has, [.. candidates.Union(old.Keys.Select(Gid.WithoutFlips))]).ToArray();
            var changed = found.Where(f => f.Tiles.Any(s => !has[s.Key].Order().SequenceEqual(s.Value.Order())) || Over(f.Tiles).Any(o => !under[o.Key].Order().SequenceEqual(o.Value.Order()))).ToArray();
            foreach (var slope in changed.SelectMany(f => f.Tiles.Keys).Concat(has.Keys.Except(found.SelectMany(f => f.Tiles.Keys)))) editor.Detach(slope);
            foreach (var id in old.Keys.Select(Gid.WithoutFlips).Except(found.Except(changed).SelectMany(f => f.Tiles.Values).SelectMany(t => t).Select(Gid.WithoutFlips))) editor.Remove(id);
            foreach (var (tiles, isSure) in changed)
                foreach (var (tile, over) in Over(tiles))
                {
                    editor.PutUnder(tile, over);
                    if (placed.Add(Gid.WithoutFlips(tile)) && !isSure) unsure++;
                    output.Add($"{Gid.TileText(tile)} under {string.Join(",", over)}{(isSure ? "" : " CHECK")} (their edges go on in it)");
                }
            var used = found.SelectMany(f => f.Tiles.Values).SelectMany(t => t).ToHashSet();
            foreach (var (id, role) in old.Where(o => !used.Contains(o.Key))) output.Add($"{Gid.TileText(id)} removed, was {role}{(under[id].Any(found.SelectMany(f => f.Tiles.Keys).Contains) ? "" : ", where the plain inside fits better")}");
            foreach (var (tiles, _) in found.Except(changed)) output.Add($"{string.Join("; ", Over(tiles).GroupBy(o => string.Join(",", o.Value)).Select(g => $"{Gid.TileText(g.Select(o => o.Key))} kept under {g.Key}"))}, since no other tile fits better");
            return (placed, unsure);

            static (uint Key, uint[] Value)[] Over(Dictionary<uint, uint[]> tiles) => [.. tiles.SelectMany(s => s.Value.Select(t => (Tile: t, Slope: s.Key))).GroupBy(p => p.Tile).Select(g => (g.Key, (uint[])[.. g.Select(p => p.Slope)]))];
        }

        void Suggest(uint[] ids)
        {
            if (ids.Length == 0) return;
            var had = ids.Where(id => editor.RoleOf(id) != null).ToArray();
            var members = asked.Concat(given.SelectMany(g => g.Tiles)).Concat(editor.Set(false)?.Tiles.Keys ?? Enumerable.Empty<uint>()).Concat(editor.Set(true)?.Tiles.Keys ?? Enumerable.Empty<uint>()).Except(removed).ToHashSet();
            var map = args.Get("from") is { } from ? new MapGuess(new TmxMap(from), args.Positional[0], args.GetAll("layer") ?? [], members) : null;
            var tileArt = new TilesetArt(file);
            var flat = ids.Except(had).Where(id => TileShape.Of(file.Tiles.GetValueOrDefault(id)) is not { IsSlope: true }).ToArray();
            ArtGuess? art = null;
            var (check, empty, count) = (0, new List<uint>(), 0);
            uint[] slopes = [.. ids.Except(had).Except(flat)];
            foreach (var id in slopes)
            {
                editor.PutSlope(id);
                output.Add($"{id} slope (its collision shape is one)");
                count++;
            }
            var (under, unsure) = slopes.Length == 0 ? ([], 0) : FindUnder(flat, slopes, needsArt: false);
            (count, check) = (count + under.Count, check + unsure);
            foreach (var id in flat.Except(under))
            {
                var guess = map?.Of(id);
                if (guess is not { IsSure: true })
                {
                    var byArt = (art ??= new(tileArt, flat, args.Get("fill") is { } fill ? file.ParseId(fill) : null)).Of(id);
                    if (guess == null || byArt is { IsSure: true })
                        guess = byArt == null || guess == null ? byArt : byArt with { IsSure = byArt.Role == guess.Role, Why = byArt.Role == guess.Role ? $"from the art and {guess.Why}" : $"from the art; the map says {guess.Role}, {guess.Why}" };
                }
                if (guess == null) { empty.Add(id); continue; }
                editor.Put(id, guess.Role);
                output.Add($"{id} {guess.Role}{(guess.IsSure ? "" : " CHECK")} ({guess.Why})");
                count++;
                if (!guess.IsSure) check++;
            }
            if (count > 0) output.Insert(0, $"suggested roles for {count} tiles, {check} marked CHECK{(art == null ? "" : $"; the art was compared with tile {art.Fill} as the plain inside")}. They are guesses: look at \"tmxcli tileset {args.Positional[1]} --picture <out.png>\" and correct one with --role <id>=<role>");
            if (empty.Count > 0) output.Add($"empty tiles left out: {string.Join(",", empty)}");
            if (had.Length > 0) output.Add($"already had a role and kept it: {string.Join(",", had)}");
        }
    }

    /// <summary>The slopes of a terrain that have one plain shape.</summary>
    static Dictionary<uint, SlopeTile> Shapes(TsxFile file, WangSet? slopes) => (slopes?.Tiles.Where(t => !WangSet.IsUnder(t.Value)) ?? []).Select(t => (t.Key, Shape: TileShape.Of(file.Tiles.GetValueOrDefault(t.Key))))
        .Where(t => t.Shape != null).ToDictionary(t => t.Key, t => new SlopeTile(t.Shape!, file.TileWidth, file.TileHeight));

    /// <summary>How the slopes' edges go on below them, and the plain inside they are compared with. Null when there are no slopes or, unless it is needed, no art to tell.</summary>
    /// <param name="more">Tiles that the plain inside can also be one of.</param>
    static (SlopeSeams Seams, uint Plain)? Seams(TsxFile file, WangSet? flat, WangSet? slopes, uint? fill, uint[] more, bool needsArt)
    {
        var shapes = Shapes(file, slopes);
        if (shapes.Count == 0) return null;
        try
        {
            var art = new TilesetArt(file);
            uint[] inside = [.. flat?.Tiles.Where(t => TerrainRole.Of(t.Value, 1) == default(TerrainRole)).Select(t => t.Key) ?? []];
            if (inside.Length == 0) inside = [.. more.Except(shapes.Keys)];
            if (fill == null && inside.Length == 0) throw new CliError("no tile is the terrain's plain inside yet, which goes under the other slopes; name it with --fill <id>");
            var plain = new ArtGuess(art, inside, fill).Fill;
            return (new(art, shapes, plain), plain);
        }
        catch (CliError) when (!needsArt) { return null; }
    }

    /// <summary>What is wrong with a terrain's slopes: shapes that don't meet, and what is below them.</summary>
    static IEnumerable<string> Problems(TsxFile file, string path, WangSet? flat, WangSet? slopes, bool isSearched = false)
    {
        if (slopes is not { HasRoles: true }) yield break;
        var shapes = Shapes(file, slopes);
        foreach (var gap in SlopeGaps.Find([.. shapes.Keys.Select(id => ($"slope {id}", (string?)SlopeGaps.PathFor(path), id, shapes[id]))], file.TileWidth, file.TileHeight)) yield return gap;
        if (Seams(file, flat, slopes, null, [], needsArt: false)?.Seams is not { } seams) yield break;
        var under = shapes.Keys.ToDictionary(s => s, s => slopes.Under.Where(u => u.Value.Contains(s)).Select(u => u.Key).ToArray());
        var bad = under.SelectMany(u => u.Value.Where(t => seams.IsBad(u.Key, t)).Select(t => (Slope: u.Key, Tile: t))).ToArray();
        if (bad.Length > 0) yield return $"these don't fit the art of the slope above them: {string.Join(", ", bad.GroupBy(b => b.Tile).Select(g => $"{Gid.TileText(g.Key)} under {string.Join(",", g.Select(b => b.Slope))}"))}{(isSearched ? ", and no other tile fits better. --remove <id> leaves the plain inside there" : ". --find-under looks for others")}";
        uint[] without = [.. seams.Cut.Where(s => under[s].Length == 0)];
        if (without.Length > 0) yield return $"no tile yet for: under:{string.Join(",", without)}, whose art looks cut off above the plain inside{(isSearched ? "; no tile fits clearly better than that" : ". --find-under looks for one")}";
    }

    /// <summary>The terrains of a tileset, with what is missing or wrong.</summary>
    static string List(TsxFile file, Arguments args)
    {
        if (new[] { "id", "box", "from", "layer", "fill", "role", "remove", "find-under" }.FirstOrDefault(args.Has) is { } option) throw new CliError($"--{option} changes the tileset; give the path to write it to as well, which can be the same");
        var sets = WangSet.AllOf(file);
        string[] all = [.. sets.Select(s => s.Terrain).Distinct()];
        if (args.Get("name") is { } name && !all.Contains(name)) throw new CliError($"no terrain named {Text.Quote(name)}. Terrains: {string.Join(", ", all.Select(Text.Quote).DefaultIfEmpty("none"))}");
        return all.Length == 0 ? "no terrains" : string.Join("\n", all.Where(n => !args.Has("name") || n == args.Get("name")).SelectMany(n =>
        {
            var (flat, slopes) = (sets.FirstOrDefault(s => s.Terrain == n && !s.IsSlopes), sets.FirstOrDefault(s => s.Terrain == n && s.IsSlopes));
            if (flat is { HasRoles: false }) return [$"{Text.Quote(n)}: {flat.Tiles.Count} tiles, made in Tiled in other terms than the roles"];
            return (IEnumerable<string>)[$"{Text.Quote(n)}: {flat?.Tiles.Count ?? 0} tiles, {slopes?.Tiles.Count ?? 0} slope tiles", .. Roles(flat), .. Roles(slopes), .. Missing(flat), .. Problems(file, args.Positional[0], flat, slopes)];
        }));

        static IEnumerable<string> Roles(WangSet? set) => set?.Tiles.Keys.GroupBy(set.Describe).Select(g => $"  {g.Key}: {string.Join(",", g)}") ?? [];
    }

    static string[] Missing(WangSet? flat)
    {
        var roles = flat?.Tiles.Values.SelectMany(w => flat.Flips.Select(f => TerrainRole.Of(WangSet.Flip(w, f), 1))).ToHashSet() ?? [];
        var missing = TerrainRole.Usual.Where(r => !roles.Contains(r)).ToArray();
        return missing.Length == 0 ? [] : [$"no tile yet for: {string.Join(", ", missing)}"];
    }

    static bool IsUnder(string role) => role.StartsWith("under:", StringComparison.Ordinal);

    /// <summary>What the plain tile gets from a role given for it or for the mirrored one.</summary>
    static string PlainRole((uint Id, string Role) given) => given.Role is "" or "slope" ? given.Role : IsUnder(given.Role) ? "under" : $"{TerrainRole.Parse(given.Role).Flip(Gid.FlipsOf(given.Id))}";

    static string Said((uint Id, string Role) given) => given.Role == "" ? $"--remove {Gid.TileText(given.Id)}" : $"{Gid.TileText(given.Id)}={given.Role}";

    static (uint[] Tiles, string Role) ParseRole(TsxFile file, string option)
    {
        var equals = option.IndexOf('=');
        if (equals < 1) throw new CliError($"expected --role <id>[,<id>...]=<role>: {option}");
        var role = option[(equals + 1)..];
        if (role != "slope" && !IsUnder(role)) TerrainRole.Parse(role);
        return ([.. option[..equals].Split(',').Select(file.ParseTile)], role);
    }
}

namespace TmxCli.Commands;

static class TerrainCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("terrain", argv, 2, "name role remove", least: 1);
        var file = new TsxFile(args.Positional[0]);
        if (args.Positional.Count == 1) return List(file, args);
        new TsxEditor(file).CheckOutput(args.Positional[1]);
        var name = args.Require("name");
        if (name == "" || name.EndsWith(" slopes", StringComparison.Ordinal)) throw new CliError("--name takes the terrain's name, such as Grass; its slopes go in a set named \"Grass slopes\" by themselves");
        var editor = new TerrainEditor(file, name);
        var given = (args.GetAll("role") ?? []).Select(r => ParseRole(file, r)).ToArray();
        var removed = (args.GetAll("remove") ?? []).Select(file.ParseId).ToArray();
        if (given.Length + removed.Length == 0) throw new CliError("give tiles their roles with --role, or take them out with --remove");
        if (given.SelectMany(g => g.Tiles).Concat(removed).GroupBy(i => i).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new CliError($"tile {Gid.TileText(twice.Key)} is given two roles");
        // A tile has one role stored, which the mirrored one has mirrored. So both can be given only if they agree, or for different slopes.
        (uint Id, string Role)[] each = [.. given.SelectMany(g => g.Tiles.Select(id => (id, g.Role))), .. removed.Select(id => (id, ""))];
        foreach (var (at, one) in each.Index())
            foreach (var other in each[(at + 1)..].Where(o => Gid.WithoutFlips(o.Id) == Gid.WithoutFlips(one.Id)))
                if (PlainRole(one) != PlainRole(other) || (IsUnder(one.Role) && SlopesIn(one.Role).Intersect(SlopesIn(other.Role)).Any()))
                    throw new CliError($"tile {Gid.WithoutFlips(one.Id)} is given two roles, {Said(one)} and {Said(other)}. Tiled stores one for both, which the mirrored tile has mirrored");

        var flips = editor.Flips;
        var output = new List<string>();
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
        editor.Save(args.Positional[1]);
        if (editor.Flips != flips) output.Add("mirrored tiles are allowed in this tileset now, for all of its terrains, as with Tiled's \"Allowed Transformations\". A role without a tile gets the mirrored tile of the opposite role");

        output.Insert(0, $"{Text.Quote(name)}: {editor.Set(false)?.Tiles.Count ?? 0} tiles, {editor.Set(true)?.Tiles.Count ?? 0} slope tiles{(editor.File.Source == file.Source ? ", nothing changed" : "")}");
        output.AddRange(Missing(editor.Set(false)));
        return string.Join("\n", output);

        IEnumerable<uint> SlopesIn(string role) => role[6..].Split(',').Select(file.ParseId);
    }

    /// <summary>The terrains of a tileset, with the roles that no tile has.</summary>
    static string List(TsxFile file, Arguments args)
    {
        if (new[] { "role", "remove" }.FirstOrDefault(args.Has) is { } option) throw new CliError($"--{option} changes the tileset; give the path to write it to as well, which can be the same");
        var sets = WangSet.AllOf(file);
        string[] all = [.. sets.Select(s => s.Terrain).Distinct()];
        if (args.Get("name") is { } name && !all.Contains(name)) throw new CliError($"no terrain named {Text.Quote(name)}. Terrains: {string.Join(", ", all.Select(Text.Quote).DefaultIfEmpty("none"))}");
        return all.Length == 0 ? "no terrains" : string.Join("\n", all.Where(n => !args.Has("name") || n == args.Get("name")).SelectMany(n =>
        {
            var made = sets.Where(s => s.Terrain == n && !s.HasRoles).Select(s => $"{Text.Quote(n)}: {s.Tiles.Count} tiles, a set of the type {s.Type} made in Tiled, without roles. Colors: {string.Join(", ", s.ColorNames.DefaultIfEmpty("none"))}").ToArray();
            var (flat, slopes) = (sets.FirstOrDefault(s => s.Terrain == n && s.HasRoles && !s.IsSlopes), sets.FirstOrDefault(s => s.Terrain == n && s.IsSlopes));
            if (flat == null && slopes == null) return made;
            return (IEnumerable<string>)[.. made, $"{Text.Quote(n)}: {flat?.Tiles.Count ?? 0} tiles, {slopes?.Tiles.Count ?? 0} slope tiles", .. Roles(flat), .. Roles(slopes), .. made.Length > 0 ? [] : Missing(flat)];
        }));

        static IEnumerable<string> Roles(WangSet? set) => set?.Tiles.Keys.GroupBy(set.Describe).Select(g => $"  {g.Key}: {string.Join(",", g)}") ?? [];
    }

    static string[] Missing(WangSet? flat)
    {
        if (flat is { HasRoles: false }) return [];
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

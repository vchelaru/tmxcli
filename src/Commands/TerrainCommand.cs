namespace TmxCli.Commands;

static class TerrainCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("terrain", argv, 2, "name id box from layer fill role remove");
        var file = new TsxFile(args.Positional[0]);
        new TsxEditor(file).CheckOutput(args.Positional[1]);
        var name = args.Require("name");
        if (name == "" || name.EndsWith(" slopes", StringComparison.Ordinal)) throw new CliError("--name takes the terrain's name, such as Grass; its slopes go in a set named \"Grass slopes\" by themselves");
        var editor = new TerrainEditor(file, name);
        var asked = file.ParseIds(args);
        var given = (args.GetAll("role") ?? []).Select(r => ParseRole(file, r)).ToArray();
        var removed = (args.GetAll("remove") ?? []).Select(file.ParseId).ToArray();
        if (asked.Length + given.Length + removed.Length == 0) throw new CliError("give the terrain's tiles with --box or --id to get roles suggested, or set them with --role");
        if (asked.Length == 0 && (args.Has("from") || args.Has("fill"))) throw new CliError("--from and --fill are for suggesting roles; name the tiles with --box or --id");
        if (args.Has("layer") && !args.Has("from")) throw new CliError("--layer needs --from <map.tmx>");
        if (given.SelectMany(g => g.Ids).Concat(removed).GroupBy(i => i).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new CliError($"tile {twice.Key} is given two roles");

        var output = new List<string>();
        var byHand = given.SelectMany(g => g.Ids).Concat(removed).ToHashSet();
        Suggest([.. asked.Where(id => !byHand.Contains(id))]);
        foreach (var id in removed) output.Add(editor.Remove(id) ? $"{id} removed" : $"{id} wasn't in it");
        var before = editor.Under;
        // The slopes come first, so that a tile under one finds it whatever the order.
        foreach (var (ids, role) in given.OrderBy(g => g.Role.StartsWith("under", StringComparison.Ordinal)))
            foreach (var id in ids)
            {
                if (role == "slope") editor.PutSlope(id);
                else if (role.StartsWith("under:", StringComparison.Ordinal)) editor.PutUnder(id, [.. role[6..].Split(',').Select(file.ParseId)]);
                else editor.Put(id, TerrainRole.Parse(role));
                output.Add($"{id} {editor.RoleOf(id)}");
            }
        // A tileset stores which slopes have the same tiles below them, so one tile can change where the others go.
        var asUnder = given.Where(g => g.Role.StartsWith("under:", StringComparison.Ordinal)).SelectMany(g => g.Ids.Select(id => (Id: id, Slopes: g.Role[6..].Split(',').Select(file.ParseId).Distinct().Order().ToArray()))).ToArray();
        foreach (var (id, slopes) in editor.Under.Select(u => (u.Key, u.Value)))
        {
            var wanted = asUnder.FirstOrDefault(u => u.Id == id).Slopes ?? [.. before.GetValueOrDefault(id, []).Except(removed)];
            if (slopes.Except(wanted).ToArray() is { Length: > 0 } more)
                throw new CliError($"tile {id} would be under {string.Join(",", more)} too, since slopes that share a tile share all of them. Give each slope only tiles that are under the same slopes: --role {id}=under:{string.Join(",", slopes)} if it fits there, or give the other tile to fewer slopes");
            if (wanted.Except(slopes).ToArray() is not { Length: > 0 } fewer) continue;
            if (asUnder.Any(u => u.Id == id)) throw new CliError($"tile {id} can't be under {string.Join(",", wanted)}, since another --role gives {string.Join(",", fewer)} a tile that isn't under all of them, and slopes that share a tile share all of them");
            output.Add($"{id} is no longer under {string.Join(",", fewer)}, which {(fewer.Length == 1 ? "has" : "have")} other tiles now");
        }
        editor.Save(args.Positional[1]);

        var roles = editor.Set(false)?.Tiles.Values.Select(w => TerrainRole.Of(w, 1)).ToHashSet() ?? [];
        var missing = TerrainRole.Usual.Where(r => !roles.Contains(r)).ToArray();
        output.Insert(0, $"{Text.Quote(name)}: {editor.Set(false)?.Tiles.Count ?? 0} tiles, {editor.Set(true)?.Tiles.Count ?? 0} slope tiles{(editor.File.Source == file.Source ? ", nothing changed" : "")}");
        if (missing.Length > 0) output.Add($"no tile yet for: {string.Join(", ", missing)}");
        return string.Join("\n", output);

        void Suggest(uint[] ids)
        {
            if (ids.Length == 0) return;
            var kept = ids.Where(id => editor.RoleOf(id) != null).ToArray();
            var members = asked.Concat(given.SelectMany(g => g.Ids)).Concat(editor.Set(false)?.Tiles.Keys ?? Enumerable.Empty<uint>()).Concat(editor.Set(true)?.Tiles.Keys ?? Enumerable.Empty<uint>()).Except(removed).ToHashSet();
            var map = args.Get("from") is { } from ? new MapGuess(new TmxMap(from), args.Positional[0], args.GetAll("layer") ?? [], members) : null;
            var tileArt = new TilesetArt(file);
            var flat = ids.Except(kept).Where(id => TileShape.Of(file.Tiles.GetValueOrDefault(id)) is not { IsSlope: true }).ToArray();
            ArtGuess? art = null;
            var (check, empty, count) = (0, new List<uint>(), 0);
            foreach (var id in ids.Except(kept))
            {
                if (!flat.Contains(id))
                {
                    editor.PutSlope(id);
                    output.Add($"{id} slope (its collision shape is one)");
                    count++;
                    continue;
                }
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
            if (kept.Length > 0) output.Add($"already had a role and kept it: {string.Join(",", kept)}");
        }
    }

    static (uint[] Ids, string Role) ParseRole(TsxFile file, string option)
    {
        var equals = option.IndexOf('=');
        if (equals < 1) throw new CliError($"expected --role <id>[,<id>...]=<role>: {option}");
        var role = option[(equals + 1)..];
        if (role != "slope" && !role.StartsWith("under:", StringComparison.Ordinal)) TerrainRole.Parse(role);
        return ([.. option[..equals].Split(',').Select(file.ParseId)], role);
    }
}

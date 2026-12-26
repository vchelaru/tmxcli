namespace TmxCli.Commands;

static class TilesetCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("tileset", argv, 1, "id type picture box", "outline");
        var file = new TsxFile(args.Positional[0]);
        var ids = args.Has("id") || args.Has("box") ? file.ParseIds(args) : null;
        var type = args.Get("type");
        var image = file.Element.First("image")!;
        var output = new List<string> { $"{file.Count} tiles of {file.Element["tilewidth"]}x{file.Element["tileheight"]}, {file.Columns} columns, {image["source"]}" };
        if (args.Has("outline") && !args.Has("picture")) throw new CliError("--outline is for --picture");
        if (args.Get("picture") is { } picture)
        {
            if (args.Has("id") || type != null) throw new CliError("--picture shows a --box of tiles or all of them, not single ones by --id or --type");
            output.Add(TilesetPicture.Draw(file, args.Get("box") is { } box ? file.ParseBox(box) : new(0, 0, file.Columns, (int)(file.Count + file.Columns - 1) / file.Columns), picture, args.Has("outline")));
            return string.Join("\n", output);
        }
        var sets = WangSet.AllOf(file);
        // In file order, and then the tiles that only a terrain lists.
        foreach (var id in file.Tiles.Keys.Concat(sets.SelectMany(s => s.Tiles.Keys).Except(file.Tiles.Keys).Order()))
        {
            var tile = file.Tiles.GetValueOrDefault(id);
            var roles = string.Concat(sets.Where(s => s.Tiles.ContainsKey(id)).SelectMany(s => s.IsSlopes && s.HasRoles && s.UsesOf(id) is { Length: > 0 } uses
                ? uses.Select(u => $" {Text.Quote(s.Terrain)}{(u.Flips == 0 ? "" : $"/{Gid.FlipLetters(u.Flips)}")}=under:{string.Join(",", u.Slopes)}") : [$" {Text.Quote(s.HasRoles ? s.Terrain : s.Name)}={s.Describe(id).Replace(' ', ':')}"]));
            if (tile == null)
            {
                if (ids?.Contains(id) != false && type == null) output.Add($"{id}{roles}");
                continue;
            }
            var tileType = tile["type"] ?? tile["class"] ?? "";
            if (ids?.Contains(id) == false || (type != null && tileType != type)) continue;
            var line = $"{id}";
            if (tileType != "") line += $" type={Text.Quote(tileType)}";
            if (tile["probability"] is { } probability) line += $" probability={probability}";
            if (tile.First("animation") is { Children.Count: > 0 }) line += " animated";
            if (tile.First("objectgroup")?.All("object").Count() is > 0 and var shapes)
                line += TileShape.Of(tile) is { } shape ? $" shape={shape.Describe(file.TileWidth, file.TileHeight)}" : $" shapes={shapes}";
            line += roles;
            output.Add(line);
            output.AddRange(Properties.Describe(file.Source, tile, "  "));
        }
        if (type == null)
        {
            var slopes = file.Tiles.Select(t => (Id: t.Key, Shape: TileShape.Of(t.Value))).Where(t => t.Shape is { IsSlope: true }).Select(t => (Name: $"slope {t.Id}", (string?)SlopeGaps.PathFor(args.Positional[0]), t.Id, new SlopeTile(t.Shape!, file.TileWidth, file.TileHeight))).ToArray();
            output.AddRange(SlopeGaps.Find(slopes, file.TileWidth, file.TileHeight).Where(g => ids?.Any(id => g.StartsWith($"slope {id} ", StringComparison.Ordinal) || g.Contains($" --id {id} ")) != false));
        }
        foreach (var id in ids?.Except(file.Tiles.Keys).Except(sets.SelectMany(s => s.Tiles.Keys)) ?? [])
            if (type == null) output.Add($"{id} has no data");
        return string.Join("\n", output);
    }
}

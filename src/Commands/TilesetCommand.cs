namespace TmxCli.Commands;

static class TilesetCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("tileset", argv, 1, "id type");
        var file = new TsxFile(args.Positional[0]);
        var ids = args.GetAll("id")?.Select(file.ParseId).ToArray();
        var type = args.Get("type");
        var image = file.Element.First("image")!;
        var output = new List<string> { $"{file.Count} tiles of {file.Element["tilewidth"]}x{file.Element["tileheight"]}, {file.Element["columns"]} columns, {image["source"]}" };
        foreach (var (id, tile) in file.Tiles)
        {
            var tileType = tile["type"] ?? tile["class"] ?? "";
            if (ids?.Contains(id) == false || (type != null && tileType != type)) continue;
            var line = $"{id}";
            if (tileType != "") line += $" type={Text.Quote(tileType)}";
            if (tile["probability"] is { } probability) line += $" probability={probability}";
            if (tile.First("animation") is { Children.Count: > 0 }) line += " animated";
            if (tile.First("objectgroup")?.All("object").Count() is > 0 and var shapes) line += $" shapes={shapes}";
            output.Add(line);
            output.AddRange(Properties.Describe(file.Source, tile, "  "));
        }
        foreach (var id in ids?.Except(file.Tiles.Keys) ?? [])
            if (type == null) output.Add($"{id} has no data");
        return string.Join("\n", output);
    }
}

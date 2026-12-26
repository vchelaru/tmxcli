namespace TmxCli.Commands;

static class FindCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("find", argv, 1, "type tile layer");
        var map = new TmxMap(args.Positional[0]);
        var wanted = args.OneOf("type", "tile") == "type" ? map.GidsOfType(args.Get("type")!, inMap: true) : [map.ParseTile(args.Get("tile")!)];
        var output = new List<string>();
        foreach (var layer in args.Get("layer") is { } name ? [map.FindLayer(name)] : map.Layers)
        {
            var cells = Enumerable.Range(0, layer.Gids.Length).Where(i => layer.Gids[i] != 0 && wanted.Contains(Gid.WithoutFlips(layer.Gids[i]))).ToList();
            if (cells.Count == 0) continue;
            output.Add($"{Text.Quote(layer.Name)} {cells.Count} cells, bounds {CellList.Bounds(map.Width, cells)}");
            output.AddRange(CellList.Lines(map.Width, cells));
        }
        return output.Count == 0 ? "none" : string.Join("\n", output);
    }
}

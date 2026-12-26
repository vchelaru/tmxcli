namespace TmxCli.Commands;

/// <summary>Paints tiles over with others wherever they are.</summary>
static class ReplaceCommand
{
    public static readonly EditCommand Command = new("replace", "tile layer box", "", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var pairs = new Dictionary<uint, uint>();
        foreach (var pair in args.GetAll("tile") ?? throw new CliError("--tile is required"))
        {
            // Tileset names can have a "=", so the split is where both sides are tiles.
            if (pair.IndexOf('=', pair.IndexOf(':') + 1) is not (> 0 and var equals)) throw new CliError($"expected --tile <tileset>:<id>=<tileset>:<id>: {pair}");
            if (!pairs.TryAdd(map.ParseTile(pair[..equals]), map.ParseTile(pair[(equals + 1)..]))) throw new CliError($"--tile {pair[..equals]} was given more than once");
        }
        var layers = args.GetAll("layer")?.Select(map.FindLayer).Distinct().ToArray() ?? map.Layers;
        var box = args.Get("box") is { } b ? CellBox.Parse(map, b) : map.Whole;

        var counts = pairs.ToDictionary(p => p.Key, _ => 0);
        var cells = new List<KeyValuePair<string, uint[]>>();
        foreach (var layer in layers)
        {
            var gids = layer.Gids.ToArray();
            foreach (var (x, y) in BlockPainter.CellsOf(box))
            {
                ref var gid = ref gids[y * map.Width + x];
                var plain = Gid.WithoutFlips(gid);
                if (!pairs.TryGetValue(plain, out var next)) continue;
                // All at once, so that two tiles can trade places.
                (gid, counts[plain]) = (next | Gid.FlipsOf(gid), counts[plain] + 1);
            }
            cells.Add(new(layer.Name, gids));
        }
        if (counts.FirstOrDefault(c => c.Value == 0) is { Key: > 0 and var unused })
            throw new CliError($"{map.TileName(unused)} isn't in {(args.Has("layer") ? string.Join(" or ", layers.Select(l => Text.Quote(l.Name))) : "any layer")}{(args.Has("box") ? $" in {box}" : "")}");
        return string.Join("\n", [editor.SetCells(cells), .. counts.Select(c => $"  {map.TileName(c.Key)} -> {map.TileName(pairs[c.Key])} x{c.Value}")]);
    }
}

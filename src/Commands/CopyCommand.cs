namespace TmxCli.Commands;

static class CopyCommand
{
    public static readonly EditCommand Command = new("copy", "layer box to to-layer from mirror", "all-layers", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        // In a batch, the map as the lines before left it is only in memory.
        var source = args.Get("from") is not { } from ? map : IsSameFile(from, map.File) ? new TmxMap(from, map.Source) : new TmxMap(from);
        var layers = args.OneOf("layer", "all-layers") == "layer" ? args.GetAll("layer")!.Distinct().Select(source.FindLayer).ToArray() : source.Layers;
        var box = CellBox.Parse(source, args.Require("box"));
        var targets = Targets(map, layers, args);
        var (toX, toY) = CellBox.ParsePair(args.Require("to"));
        var (mirrorX, mirrorY) = args.Get("mirror") switch
        {
            null => (false, false),
            "h" => (true, false),
            "v" => (false, true),
            var other => throw new CliError($"--mirror must be h or v, got {Text.Quote(other)}"),
        };
        new CellBox(toX, toY, toX + box.Width, toY + box.Height).InsideOf(map);

        return string.Join("\n", layers.Zip(targets, Copy));

        string Copy(Layer from, Layer to)
        {
            var gids = to.Gids.ToArray();
            for (var y = 0; y < box.Height; y++)
                for (var x = 0; x < box.Width; x++)
                {
                    var fromX = mirrorX ? box.Width - 1 - x : x;
                    var fromY = mirrorY ? box.Height - 1 - y : y;
                    gids[(toY + y) * map.Width + toX + x] = Mirror(Convert(from.Gids[(box.Top + fromY) * source.Width + box.Left + fromX]));
                }
            return $"{Text.Quote(to.Name)}: {editor.SetCells(to, gids)} cells changed";
        }

        // Tiled applies the diagonal flip before the other two, so toggling H or V mirrors a tile that is already flipped or rotated.
        uint Mirror(uint gid) => gid == 0 ? 0 : gid ^ (mirrorX ? Gid.H : 0) ^ (mirrorY ? Gid.V : 0);

        // The same tile in the target map's numbering.
        uint Convert(uint gid)
        {
            if (gid == 0 || source == map) return gid;
            var (tileset, id) = source.TileOf(gid);
            var key = tileset.Key;
            var mine = map.Tilesets.FirstOrDefault(t => t.Key == key)
                ?? throw new CliError($"{map.File} doesn't use tileset {Text.Quote(tileset.Name)} ({key}), which the box needs; add it in Tiled first");
            return mine.FirstGid + id | Gid.FlipsOf(gid);
        }
    }

    /// <summary>The layer each source layer is written to.</summary>
    static Layer[] Targets(TmxMap map, Layer[] layers, Arguments args)
    {
        if (args.Get("to-layer") is { } name)
            return args.Has("layer") && layers.Length == 1 ? [map.FindLayer(name)] : throw new CliError("--to-layer works only with a single --layer");
        var missing = layers.Where(l => map.Layers.All(m => m.Name != l.Name)).Select(l => Text.Quote(l.Name)).ToArray();
        if (missing.Length > 0)
            throw new CliError($"{map.File} has no layer named {string.Join(" or ", missing)}; add it with \"tmxcli layer --add\", or name only the layers to copy with --layer");
        return [.. layers.Select(l => map.FindLayer(l.Name))];
    }

    static bool IsSameFile(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}

namespace TmxCli.Commands;

static class CopyCommand
{
    public static readonly EditCommand Command = new("copy", "layer box to to-layer map-layer from mirror", "all-layers", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        // In a batch, the map as the lines before left it is only in memory.
        var source = args.Get("from") is not { } from ? map : IsSameFile(from, map.File) ? new TmxMap(from, map.Source) : new TmxMap(from);
        var renames = args.GetAll("map-layer")?.Select(Rename.Parse).ToArray() ?? [];
        // --map-layer alone also picks the layers.
        var layers = renames.Length > 0 && !args.Has("layer") && !args.Has("all-layers") ? source.Layers.Where(l => renames.Any(r => r.From.Matches(l.Name))).ToArray()
            : args.OneOf("layer", "all-layers") == "layer" ? args.GetAll("layer")!.Distinct().Select(source.FindLayer).ToArray() : source.Layers;
        if (renames.FirstOrDefault(r => !layers.Any(l => r.From.Matches(l.Name))) is { } unused)
            throw new CliError($"--map-layer {unused.From}={unused.To} matches none of the layers to copy from {source.File}");
        var box = CellBox.Parse(source, args.Require("box"));
        var targets = Targets(map, layers, renames, args);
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
            return $"{(from.Name == to.Name ? "" : $"{Text.Quote(from.Name)} -> ")}{Text.Quote(to.Name)}: {editor.SetCells(to, gids)} cells changed";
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
    static Layer[] Targets(TmxMap map, Layer[] layers, Rename[] renames, Arguments args)
    {
        if (args.Get("to-layer") is { } name)
            return args.Has("layer") && layers.Length == 1 && renames.Length == 0 ? [map.FindLayer(name)] : throw new CliError("--to-layer works only with a single --layer and without --map-layer");
        var names = layers.Select(l => Rename.Apply(renames, l.Name)).ToArray();
        if (layers.Zip(names).GroupBy(p => p.Second).FirstOrDefault(g => g.Count() > 1) is { } clash)
            throw new CliError($"{string.Join(" and ", clash.Select(p => Text.Quote(p.First.Name)))} would both be written to {Text.Quote(clash.Key)}; copy them one at a time");
        var missing = names.Where(n => map.Layers.All(m => m.Name != n)).Select(Text.Quote).ToArray();
        if (missing.Length > 0)
            throw new CliError($"{map.File} has no layer named {string.Join(" or ", missing)}; add it with \"tmxcli layer --add\", or name only the layers to copy with --layer");
        return [.. names.Select(map.FindLayer)];
    }

    /// <summary>One --map-layer: the source layers it matches and the name each is written to.</summary>
    record Rename(NamePattern From, NamePattern To)
    {
        public static Rename Parse(string text)
        {
            if (text.Split('=') is not [var from, var to]) throw new CliError($"expected --map-layer <from>=<to>: {text}");
            var rename = new Rename(new(from), new(to));
            if (rename.From.Stars > 1 || rename.To.Stars > 1) throw new CliError($"--map-layer {text}: use at most one * on each side");
            return rename.To.Stars > rename.From.Stars ? throw new CliError($"--map-layer {text}: a * on the right needs one on the left") : rename;
        }

        /// <summary>A full name wins over a pattern, and the first pattern over later ones.</summary>
        public static string Apply(Rename[] renames, string name) => renames.Where(r => r.From.Matches(name)).OrderBy(r => r.From.Stars).FirstOrDefault() is not { } rename ? name
            : rename.To.Fill(rename.From.Stars > 0 ? rename.From.StarOf(name) : "");
    }

    static bool IsSameFile(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}

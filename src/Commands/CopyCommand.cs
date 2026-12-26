namespace TmxCli.Commands;

static class CopyCommand
{
    public static readonly EditCommand Command = new("copy", "layer box to to-layer map-layer from mirror", "all-layers objects", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var source = args.Get("from") is { } from ? ReadSource(map, from) : map;
        if (!args.Has("layer") && !args.Has("all-layers") && !args.Has("map-layer")) return CopyThing(map, source, args, editor);
        var renames = args.GetAll("map-layer")?.Select(Rename.Parse).ToArray() ?? [];
        // --map-layer alone also picks the layers.
        var layers = renames.Length > 0 && !args.Has("layer") && !args.Has("all-layers") ? source.Layers.Where(l => renames.Any(r => r.From.Matches(l.Name))).ToArray()
            : args.OneOf("layer", "all-layers") == "layer" ? args.GetAll("layer")!.Distinct().Select(source.FindLayer).ToArray() : source.Layers;
        if (renames.FirstOrDefault(r => !layers.Any(l => r.From.Matches(l.Name))) is { } unused)
            throw new CliError($"--map-layer {unused.From}={unused.To} matches none of the layers to copy from {source.File}");
        var box = CellBox.Parse(source, args.Require("box"));
        var targets = Targets(map, layers, renames, args);
        var (toX, toY) = CellBox.ParsePair(args.Require("to"));
        var mirror = Mirror.Parse(args.Get("mirror"));
        new CellBox(toX, toY, toX + box.Width, toY + box.Height).InsideOf(map);

        var output = MapEditor.Changes(layers.Zip(targets, Copy));
        var objects = source.Objects.Where(o => o.IsOn(source, box) && o.Bounds.Bottom > box.Top * source.TileHeight).ToArray();
        if (!args.Has("objects")) return output + (objects.Length == 0 ? "" : $"\nobjects in the box were not copied: {string.Join(", ", objects.Select(o => o.Id))}; --objects takes them along");
        if (mirror != default) throw new CliError("--objects doesn't work with --mirror");
        return output + $"\n{DescribeCopies(editor.CopyObjects(source, objects, (toX - box.Left) * map.TileWidth, (toY - box.Top) * map.TileHeight))}";

        (string, int) Copy(Layer from, Layer to)
        {
            var gids = to.Gids.ToArray();
            for (var y = 0; y < box.Height; y++)
                for (var x = 0; x < box.Width; x++)
                {
                    var (fromX, fromY) = mirror.CellIn(box, x, y);
                    gids[(toY + y) * map.Width + toX + x] = mirror.Tile(map.Convert(source, from.Gids[fromY * source.Width + fromX]));
                }
            return ($"{(from.Name == to.Name ? "" : $"{Text.Quote(from.Name)} -> ")}{Text.Quote(to.Name)}", editor.SetCells(to, gids));
        }
    }

    /// <summary>Copies what stands in the box, on whichever layers, without the ground.</summary>
    static string CopyThing(TmxMap map, TmxMap source, Arguments args, MapEditor editor)
    {
        if (new[] { "to-layer", "mirror", "objects" }.FirstOrDefault(args.Has) is { } option) throw new CliError($"--{option} needs --layer <name> or --all-layers; without those, the thing in the box is copied with its objects");
        var box = CellBox.Parse(source, args.Require("box"));
        var (toX, toY) = CellBox.ParsePair(args.Require("to"));
        new CellBox(toX, toY, toX + box.Width, toY + box.Height).InsideOf(map);
        var thing = new Thing(source, box, null, [], refuse: true);
        if (thing.IsEmpty) throw new CliError($"nothing stands out from the ground in {box}. --layer <name> or --all-layers copies the ground too");
        var cells = new Dictionary<string, uint[]>();
        var notes = thing.Put(map, name => cells.TryGetValue(name, out var gids) ? gids : cells[name] = [.. map.FindLayer(name).Gids], toX, toY);
        string[] output = [.. thing.Describe(), .. notes];
        var copies = editor.CopyObjects(source, thing.Objects, (toX - box.Left) * map.TileWidth, (toY - box.Top) * map.TileHeight);
        return string.Join("\n", [editor.SetCells(cells), .. copies.Length > 0 ? [DescribeCopies(copies)] : Array.Empty<string>(), .. output]);
    }

    static string DescribeCopies(int[] ids) => ids.Length == 0 ? "no objects in the box" : $"new objects: {string.Join(", ", ids)}";

    /// <summary>The map that --from names. In a batch, the map as the lines before left it is only in memory.</summary>
    public static TmxMap ReadSource(TmxMap map, string from) => IsSameFile(from, map.File) ? new TmxMap(from, map.Source) : new TmxMap(from);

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

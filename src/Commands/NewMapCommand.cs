using System.Text;

namespace TmxCli.Commands;

static class NewMapCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("new-map", argv, 1, Options, Switches);
        var output = args.Positional[0];
        var (map, result) = Make(args, output);
        File.WriteAllBytes(output, Encoding.Latin1.GetBytes(map.Source));
        return result;
    }

    public const string Options = "like size tileset layer keep-layer keep-side", Switches = "keep-border";

    /// <returns>The new map and what to print. Nothing is saved.</returns>
    public static (TmxMap Map, string Output) Make(Arguments args, string output)
    {
        if (!output.EndsWith(".tmx", StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a .tmx path: {output}");
        if (File.Exists(output)) throw new CliError($"{output} exists already; pick another path");
        var size = args.Get("size") is { } given ? CellBox.ParsePair(given) : default((int Width, int Height)?);
        if (size is { } s && (s.Width < 1 || s.Height < 1)) throw new CliError("--size needs a width and height of at least 1");
        var tilesets = (args.GetAll("tileset") ?? []).Select(t => new TsxFile(t)).ToArray();
        var kept = "";
        if (!args.Has("like") && (args.Has("keep-layer") || args.Has("keep-border") || args.Has("keep-side"))) throw new CliError("--keep-layer, --keep-border and --keep-side take something over from the map that --like names");
        var map = new TmxMap(output, args.Get("like") is { } like ? Emptied(new TmxMap(like)) : Blank());

        foreach (var tileset in tilesets)
        {
            var editor = new MapEditor(map);
            if (MapTilesetCommand.Add(map, editor, tileset)) map = new(output, editor.Apply());
        }
        return (map, $"{map.Width}x{map.Height} cells of {map.TileWidth}x{map.TileHeight}\ntilesets: {string.Join(", ", map.Tilesets.Select(t => Text.Quote(t.Name)))}\n" +
            $"layers: {string.Join(", ", map.AnyLayers.Select(l => Text.Quote(l["name"] ?? "") + (l.Name == "objectgroup" ? " (objects)" : "") + (l["visible"] == "0" ? " (hidden)" : "")))}{(kept == "" ? "" : "\n" + kept)}");

        string Relative(string file) => Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(output))!, Path.GetFullPath(file)).Replace('\\', '/');

        // The other map's settings, tilesets and layers, with nothing in them.
        string Emptied(TmxMap source)
        {
            if (args.Has("layer")) throw new CliError("--layer is for a map without --like, which already gives the layers; change them with \"tmxcli layer\"");
            if (args.Has("keep-border") && args.Has("keep-side")) throw new CliError("--keep-border keeps all sides; give --keep-side alone for some of them");
            if (args.Has("keep-layer") || args.Has("keep-border") || args.Has("keep-side"))
            {
                var frame = new Frame(source, args.GetAll("keep-layer") ?? [], args.Has("keep-border") ? Sides.Left | Sides.Right | Sides.Top | Sides.Bottom : BlockCommands.SidesOf(args, "keep-side"));
                var cleared = new MapEditor(source);
                foreach (var layer in source.Layers) cleared.SetCells(layer, frame.Kept(layer));
                foreach (var group in source.Groups) cleared.RemoveChildren(group, [.. group.All("object")]);
                (source, kept) = frame.Fit(new(source.File, cleared.Apply()), size?.Width ?? source.Width, size?.Height ?? source.Height);
            }
            var editor = new MapEditor(source);
            var (width, height) = size ?? (source.Width, source.Height);
            SetSize(source.Element, MapEditor.MapOrder);
            foreach (var layer in source.Layers)
            {
                SetSize(layer.Element, MapEditor.LayerOrder);
                if (kept == "") editor.WriteCells(layer, new uint[width * height], width);
            }
            foreach (var group in source.Groups) editor.RemoveChildren(group, [.. group.All("object")]);
            if (source.Element["nextobjectid"] != null) editor.SetAttribute(source.Element, "nextobjectid", "1", MapEditor.MapOrder);
            var folder = Path.GetDirectoryName(Path.GetFullPath(source.File))!;
            if (!string.Equals(folder, Path.GetDirectoryName(Path.GetFullPath(output)), StringComparison.OrdinalIgnoreCase))
                foreach (var tileset in source.Element.All("tileset"))
                    editor.SetAttribute(tileset, "source", Relative(Path.Combine(folder, tileset["source"]
                        ?? throw new CliError($"{source.File} has the tileset {Text.Quote(tileset["name"] ?? "")} embedded; write the new map in the same folder"))), "firstgid source");
            return editor.Apply();

            void SetSize(XmlElement element, string order)
            {
                editor.SetOrRemoveAttribute(element, "width", $"{width}", order);
                editor.SetOrRemoveAttribute(element, "height", $"{height}", order);
            }
        }

        string Blank()
        {
            var layers = args.GetAll("layer") ?? [];
            if (size is not { } cells || tilesets.Length == 0 || layers.Count == 0)
                throw new CliError("give --like <map.tmx>, one of the game's maps, to get its layers and tilesets. For a game without maps give --size, --tileset and --layer");
            if (layers.Contains("") || layers.Distinct().Count() < layers.Count) throw new CliError("each --layer needs a name of its own");
            var rows = Csv.Encode(new uint[cells.Width * cells.Height], cells.Width, "\n");
            return $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<map version=\"1.10\" orientation=\"orthogonal\" renderorder=\"right-down\" width=\"{cells.Width}\" height=\"{cells.Height}\" " +
                $"tilewidth=\"{tilesets[0].TileWidth}\" tileheight=\"{tilesets[0].TileHeight}\" infinite=\"0\" nextlayerid=\"{layers.Count + 1}\" nextobjectid=\"1\">\n" +
                string.Concat(layers.Select((l, i) => $" <layer id=\"{i + 1}\" name=\"{XmlElement.EscapeAttribute(l)}\" width=\"{cells.Width}\" height=\"{cells.Height}\">\n  <data encoding=\"csv\">\n{rows}\n</data>\n </layer>\n")) + "</map>\n";
        }
    }
}

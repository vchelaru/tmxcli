namespace TmxCli.Commands;

static class RenderCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("render", argv, 2, "box layer glue scale layers view", "hidden ids");
        var map = new TmxMap(args.Positional[0]);
        var path = args.Positional[1];
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a .png path: {path}");
        var box = args.Get("box") is { } b ? CellBox.Parse(map, b) : map.Whole;
        var scale = args.Get("scale") is not { } s ? 1 : int.TryParse(s, out var n) && n is >= 1 and <= 8 ? n : throw new CliError($"--scale takes a whole number from 1 to 8: {s}");
        var hidden = args.Has("hidden");
        if (args.Has("layer") && hidden) throw new CliError("--layer already draws hidden layers; drop --hidden");
        if (args.Has("layer") && (args.Has("layers") || args.Has("view"))) throw new CliError("--layer draws only the layers it names; it can't be combined with --layers or --view");
        var chosen = args.GetAll("layer")?.Select(map.FindLayer).ToArray();

        if (args.Has("ids"))
        {
            if (new[] { "hidden", "glue", "scale", "layers", "view" }.FirstOrDefault(args.Has) is { } other) throw new CliError($"--{other} doesn't apply to --ids, which draws every layer, hidden ones too, at its own scale; --layer limits it");
            return IdPanels.Draw(map, box, chosen ?? map.Layers, path);
        }
        var items = args.Get("glue") is { } screen ? GlueItem.Read(screen) : null;

        var canvas = new Canvas(map, box);
        var layers = LayerView.Apply(map, chosen ?? [.. map.Layers.Where(l => l.Visible || hidden)], args.Get("layers") ?? "");
        var legend = Array.Empty<string>();
        var size = args.GetAll("view") is { } views ? DrawViews(views) : DrawOne();
        return items == null ? size : string.Join("\n", [size, legend.Length == 0 ? "no placed items" : "items (number name type cell)", .. legend]);

        string DrawOne()
        {
            Canvas.WritePng(path, Picture(layers), canvas.Width * scale, canvas.Height * scale);
            return $"{canvas.Width * scale}x{canvas.Height * scale}";
        }

        // Each view starts from the layers that --layers left, and has its title above it.
        string DrawViews(List<string> views)
        {
            const int gap = 24;
            var textScale = scale + 2;
            var titleHeight = (PixelFont.Height + 3) * textScale;
            var parts = views.Select(v => v.Split('=', 2)).Select(v => (Title: v[0].Trim(), Layers: LayerView.Apply(map, layers, v.ElementAtOrDefault(1) ?? ""))).ToArray();
            if (parts.Any(p => p.Title == "")) throw new CliError("--view needs a title: --view \"<title>=<changes>\"");
            var (width, height) = (canvas.Width * scale, canvas.Height * scale);
            var cellWidth = Math.Max(width, parts.Max(p => PixelFont.Width(p.Title)) * textScale);
            var (columns, sheetWidth, sheetHeight) = Sheet.Arrange(parts.Length, cellWidth, titleHeight + height, gap);
            var sheet = new Sheet(sheetWidth, sheetHeight);
            for (var i = 0; i < parts.Length; i++)
            {
                var (left, top) = (gap + i % columns * (cellWidth + gap), gap + i / columns * (titleHeight + height + gap));
                sheet.Write(parts[i].Title, left, top, textScale, Sheet.White, Sheet.Background);
                var picture = Picture(parts[i].Layers);
                for (var y = 0; y < height; y++)
                    for (var x = 0; x < width; x++) sheet.Blend(left + x, top + titleHeight + y, picture.AsSpan((y * width + x) * 4, 4));
            }
            Canvas.WritePng(path, sheet.Pixels, sheetWidth, sheetHeight);
            return $"{sheetWidth}x{sheetHeight}, {columns} views per row:\n" + string.Join("\n", parts.Select(p => $"  {p.Title}"));
        }

        byte[] Picture(Layer[] shown)
        {
            Array.Clear(canvas.Pixels);
            foreach (var layer in shown) canvas.Draw(layer);
            if (items != null) legend = [.. items.Select((item, i) => Mark(map, canvas, item, i + 1))];
            return canvas.Enlarge(scale);
        }
    }

    /// <summary>Draws an item's number at its position and returns its legend line.</summary>
    static string Mark(TmxMap map, Canvas canvas, GlueItem item, int number)
    {
        var (x, y) = ((int)Math.Floor(item.X / map.TileWidth), (int)Math.Floor(item.Y / map.TileHeight));
        var line = $"  {number} {Text.Quote(item.Name)} {item.Type[(item.Type.LastIndexOf('\\') + 1)..]} {x},{y}";
        if (!canvas.DrawMarker(number, item.X, item.Y)) line += " outside the picture";
        if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return line;
        var solid = map.Layers.Where(l => l.Name.Equals("GameplayLayer", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.Gids[y * map.Width + x]).Where(gid => gid != 0).Select(map.TypeOf)
            .FirstOrDefault(type => type?.EndsWith("SolidCollision", StringComparison.Ordinal) == true);
        return solid == null ? line : $"{line} ON {solid}";
    }
}

namespace TmxCli.Commands;

static class RenderCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("render", argv, 2, "box layer glue scale layers view engine type", "hidden ids collision outline grid no-objects");
        var map = new TmxMap(args.Positional[0]);
        var path = args.Positional[1];
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a .png path: {path}");
        var box = args.Get("box") is { } b ? CellBox.Parse(map, b) : map.Whole;
        var scale = args.Get("scale") is not { } s ? 1 : int.TryParse(s, out var n) && n is >= 1 and <= 8 ? n : throw new CliError($"--scale takes a whole number from 1 to 8: {s}");
        var hidden = args.Has("hidden");
        if (args.Has("layer") && hidden) throw new CliError("--layer already draws hidden layers; drop --hidden");
        if (args.Has("layer") && (args.Has("layers") || args.Has("view"))) throw new CliError("--layer draws only the layers it names; it can't be combined with --layers or --view");
        if (args.Has("engine") && !args.Has("collision")) throw new CliError("--engine says how collision is made, so it needs --collision");
        if (args.Has("type") && !args.Has("collision")) throw new CliError("--type adds a type to the collision, so it needs --collision");
        if (args.Has("outline") && !args.Has("collision")) throw new CliError("--outline says how collision is drawn, so it needs --collision");
        var chosen = args.GetAll("layer")?.Select(map.FindLayer).ToArray();

        if (args.Has("ids"))
        {
            if (new[] { "hidden", "glue", "scale", "layers", "view", "collision", "engine", "type", "outline", "grid", "no-objects" }.FirstOrDefault(args.Has) is { } other) throw new CliError($"--{other} doesn't apply to --ids, which draws every layer, hidden ones too, at its own scale; --layer limits it");
            return IdPanels.Draw(map, box, chosen ?? map.Layers, path);
        }
        var items = args.Get("glue") is { } screen ? GlueItem.Read(screen) : null;

        var canvas = new Canvas(map, box);
        var overlay = args.Has("collision") ? new CollisionOverlay(map, box, scale, CollisionRule.For(map.File, args.Get("engine")), Collision.ParseTypes(args, map), args.Has("outline")) : null;
        var grid = args.Has("grid") ? new Grid(map, box, scale) : null;
        // As in the game, every layer's collision counts, whether its art shows or not.
        var start = new LayerView(chosen ?? [.. map.Layers.Where(l => l.Visible || hidden)], [.. (chosen ?? map.Layers).Select(l => new CollisionLayer(l, false))])
            .Change(map, args.Get("layers") ?? "");
        // --layer draws just what it names.
        var tileObjects = map.Objects.Where(o => o.Shape == "tile").ToArray();
        var objects = tileObjects.Where(o => chosen == null && !args.Has("no-objects") && (hidden || (o.Group["visible"] != "0" && o.Element["visible"] != "0"))).ToArray();
        var failed = new SortedDictionary<int, string>();
        var legend = Array.Empty<string>();
        var size = args.GetAll("view") is { } views ? DrawViews(views) : DrawOne();
        if (tileObjects.Length > 0) size += $"\n{DescribeObjects()}";
        if (overlay != null) size += $"\n{overlay.Describe()}";
        if (grid != null) size += $"\n{grid.Describe()}";
        return items == null ? size : string.Join("\n", [size, legend.Length == 0 ? "no placed items" : "items (number name type cell)", .. legend]);

        string DescribeObjects()
        {
            var drawn = objects.Length - failed.Count;
            var others = tileObjects.Length - objects.Length;
            return $"tile objects: {drawn} drawn{(drawn > 0 ? " (--no-objects leaves them out)" : "")}"
                + (others > 0 ? $", {others} not drawn{(chosen != null ? ", since --layer draws only its layers" : args.Has("no-objects") ? "" : ", since they are hidden; --hidden draws them")}" : "")
                + string.Concat(failed.Select(f => $"\n  object {f.Key} not drawn: {f.Value}"));
        }

        string DrawOne()
        {
            var (pixels, width, height) = Framed(start);
            return Save(pixels, width, height);
        }

        (byte[] Pixels, int Width, int Height) Framed(LayerView view)
        {
            var (width, height) = (canvas.Width * scale, canvas.Height * scale);
            return grid == null ? (Picture(view), width, height) : grid.Frame(Picture(view), width, height);
        }

        string Save(byte[] pixels, int width, int height)
        {
            if (overlay != null) (pixels, width, height) = overlay.AddKey(pixels, width, height);
            Canvas.WritePng(path, pixels, width, height);
            return $"{width}x{height}";
        }

        // Each view starts from the layers that --layers left, and has its title above it.
        string DrawViews(List<string> views)
        {
            const int gap = 24;
            var textScale = scale + 2;
            var titleHeight = (PixelFont.Height + 3) * textScale;
            var parts = views.Select(TitleAndChanges).Select(v => (Title: v.Title.Trim(), View: start.Change(map, v.Changes))).ToArray();
            if (parts.Any(p => p.Title == "")) throw new CliError("--view needs a title: --view \"<title>=<changes>\"");
            var (picture, width, height) = Framed(parts[0].View);
            var cellWidth = Math.Max(width, parts.Max(p => PixelFont.Width(p.Title)) * textScale);
            var (columns, sheetWidth, sheetHeight) = Sheet.Arrange(parts.Length, cellWidth, titleHeight + height, gap);
            var sheet = new Sheet(sheetWidth, sheetHeight);
            for (var i = 0; i < parts.Length; i++)
            {
                var (left, top) = (gap + i % columns * (cellWidth + gap), gap + i / columns * (titleHeight + height + gap));
                sheet.Write(parts[i].Title, left, top, textScale, Sheet.White, Sheet.Background);
                if (i > 0) picture = Framed(parts[i].View).Pixels;
                for (var y = 0; y < height; y++)
                    for (var x = 0; x < width; x++) sheet.Blend(left + x, top + titleHeight + y, picture.AsSpan((y * width + x) * 4, 4));
            }
            return $"{Save(sheet.Pixels, sheetWidth, sheetHeight)}, {columns} views per row:\n" + string.Join("\n", parts.Select(p => $"  {p.Title}"));
        }

        // A title can have "=" in it too, so it ends at the first one that only changes follow.
        static (string Title, string Changes) TitleAndChanges(string view)
        {
            for (var i = view.IndexOf('='); i >= 0; i = view.IndexOf('=', i + 1))
                if (Text.SplitWords(view[(i + 1)..]).All(w => w is ['+' or '-' or '=', ..])) return (view[..i], view[(i + 1)..]);
            return !view.Contains('=') ? (view, "") : throw new CliError($"--view \"{view}\": what follows the title and its \"=\" are changes, expected +<layer>, -<layer> or =<layer> for each. A title that has \"=\" in it and no changes needs another \"=\" at its end");
        }

        byte[] Picture(LayerView view)
        {
            Array.Clear(canvas.Pixels);
            if (objects.Length == 0) foreach (var layer in view.Shown) canvas.Draw(layer);
            else foreach (var element in map.AnyLayers)
            {
                if (view.Shown.FirstOrDefault(l => l.Element == element) is { } layer) canvas.Draw(layer);
                // Tiled draws a group's objects from top to bottom unless told to keep their order.
                foreach (var o in objects.Where(o => o.Group == element).OrderBy(o => element["draworder"] == "index" ? 0 : o.Y))
                    try { canvas.Draw(o); }
                    catch (CliError e) { failed[o.Id] = e.Message; }
            }
            var art = canvas.Enlarge(scale);
            overlay?.Draw(art, view.Collision);
            if (items == null) return art;
            // Markers go on top of the collision.
            if (overlay != null)
            {
                // At scale 1 the art is the canvas itself.
                art = [.. art];
                Array.Clear(canvas.Pixels);
            }
            legend = [.. items.Select((item, i) => Mark(map, canvas, item, i + 1))];
            var marked = canvas.Enlarge(scale);
            if (overlay == null) return marked;
            for (var i = 0; i < art.Length; i += 4)
                if (marked[i + 3] != 0) marked.AsSpan(i, 4).CopyTo(art.AsSpan(i));
            return art;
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

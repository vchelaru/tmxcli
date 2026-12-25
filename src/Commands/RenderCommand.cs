namespace TmxCli.Commands;

static class RenderCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("render", argv, 2, "box layer glue scale", "hidden ids");
        var map = new TmxMap(args.Positional[0]);
        var path = args.Positional[1];
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a .png path: {path}");
        var box = args.Get("box") is { } b ? CellBox.Parse(map, b) : map.Whole;
        var scale = args.Get("scale") is not { } s ? 1 : int.TryParse(s, out var n) && n is >= 1 and <= 8 ? n : throw new CliError($"--scale takes a whole number from 1 to 8: {s}");
        var hidden = args.Has("hidden");
        if (args.Has("layer") && hidden) throw new CliError("--layer already draws hidden layers; drop --hidden");
        var chosen = args.GetAll("layer")?.Select(map.FindLayer).ToArray();

        if (args.Has("ids"))
        {
            if (new[] { "hidden", "glue", "scale" }.FirstOrDefault(args.Has) is { } other) throw new CliError($"--{other} doesn't apply to --ids, which draws hidden layers too and picks its own scale");
            return IdPanels.Draw(map, box, chosen ?? map.Layers, path);
        }
        var items = args.Get("glue") is { } screen ? GlueItem.Read(screen) : null;

        var canvas = new Canvas(map, box);
        foreach (var layer in map.Layers.Where(l => chosen?.Contains(l) ?? (l.Visible || hidden))) canvas.Draw(layer);
        var legend = items?.Select((item, i) => Mark(map, canvas, item, i + 1)).ToArray();
        Canvas.WritePng(path, canvas.Enlarge(scale), canvas.Width * scale, canvas.Height * scale);
        var size = $"{canvas.Width * scale}x{canvas.Height * scale}";
        return legend == null ? size : string.Join("\n", [size, legend.Length == 0 ? "no placed items" : "items (number name type cell)", .. legend]);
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

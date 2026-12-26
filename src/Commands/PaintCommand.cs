namespace TmxCli.Commands;

/// <summary>Paints and erases terrain of any shape.</summary>
static class PaintCommand
{
    public static readonly EditCommand Command = new("paint", "terrain color to-layer box erase draw at profile down-to open", "", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var (tileset, sets) = TerrainTiles.Find(map, args.Require("terrain"));
        var set = sets.FirstOrDefault(s => !s.IsSlopes);
        var color = set == null ? 1 : ColorOf(set, args.Get("color"));
        var layer = args.Get("to-layer") is { } name ? map.FindLayer(name).Name : map.Layers is [var only] ? only.Name : throw new CliError($"pass --to-layer <name>, the layer to paint on. Layers: {string.Join(", ", map.Layers.Select(l => Text.Quote(l.Name)))}");
        var hasRoles = set is not { HasRoles: false };
        if (!hasRoles && new[] { "profile", "open" }.FirstOrDefault(args.Has) is { } option)
            throw new CliError($"--{option} is for terrain whose tiles have roles, and those of {Text.Quote(set!.Name)} have none. {(option == "profile" ? "Give the shape with --draw or --box" : "It never has an edge inside the shape")}");
        var drawing = new TerrainDrawing(map) { Open = SidesOf(args) };
        foreach (var box in args.GetAll("box") ?? []) drawing.Fill(CellBox.Parse(map, box), '#');
        foreach (var box in args.GetAll("erase") ?? []) drawing.Fill(CellBox.Parse(map, box, "erase"), '-');
        if (args.Has("draw") && args.Has("profile")) throw new CliError("give either --draw or --profile");
        if ((args.Has("draw") || args.Has("profile")) != args.Has("at")) throw new CliError("--draw and --at x,y go together: the drawing, and the cell of its top left character. So do --profile and --at: the steps, and the ground's first top cell");
        if (args.Has("down-to") && !args.Has("profile")) throw new CliError("--down-to is for --profile");
        if (args.Get("draw") is { } text)
        {
            var (x, y) = CellBox.ParsePair(args.Get("at")!);
            drawing.Draw(text, x, y);
        }
        if (drawing.Cells.Count == 0 && !args.Has("profile")) throw new CliError("give the shape: --draw <rows> --at x,y, --profile <steps> --at x,y, --box x,y,w,h or --erase x,y,w,h");

        if (!hasRoles) return TerrainBrush.Paint(map, tileset, set!, color, layer, drawing, editor);
        var tiles = TerrainTiles.Of(map, tileset, sets, layer);
        if (args.Get("profile") is { } profile)
        {
            var (left, top) = CellBox.ParsePair(args.Get("at")!);
            var last = args.Get("down-to") is not { } row ? map.Height - 1 : int.TryParse(row, out var n) && n >= 0 && n < map.Height ? n : throw new CliError($"--down-to takes a row from 0 to {map.Height - 1}: {row}");
            var art = map.FindLayer(tiles.Layer).Gids;
            var (cleared, hanging) = Profile.Draw(drawing, map, profile, left, top, last, i => tiles.Has(art[i]));
            if (cleared.Length > 0) drawing.Notes.Add($"cleared {cleared.Length} cells of the ground that was here above the surface or in a gap:\n{CellList.Rows(map, [.. cleared])}");
            if (hanging.Length > 0) drawing.Notes.Add($"left {hanging.Length} cells of it that hang above the surface; --erase takes them away:\n{CellList.Rows(map, [.. hanging])}");
        }
        return TerrainPainter.Paint(map, tiles, drawing, editor);
    }

    /// <summary>The number of the color to paint, by its name or number.</summary>
    static int ColorOf(WangSet set, string? given)
    {
        var name = $"terrain {Text.Quote(set.Name)}";
        var colors = $"Colors: {string.Join(", ", set.ColorNames.DefaultIfEmpty("none"))}";
        if (given == null) return set.Colors.Length == 1 ? 1 : throw new CliError($"{name} has {set.Colors.Length} colors; pass --color with the one to paint. {colors}");
        return Enumerable.Range(1, set.Colors.Length).Where(n => set.Colors[n - 1] == given || $"{n}" == given).ToArray() switch
        {
            [var one] => one,
            [] => throw new CliError($"{name} has no color {Text.Quote(given)}. {colors}"),
            var many => throw new CliError($"--color {Text.Quote(given)} can be the colors {string.Join(" and ", many)} of {name}; {(int.TryParse(given, out _) ? "rename one in Tiled first" : "pass the number")}. {colors}"),
        };
    }

    static Sides SidesOf(Arguments args) => (args.Get("open")?.Split(',') ?? []).Aggregate(Sides.None, (all, side) => all | side switch
    {
        "left" => Sides.Left,
        "right" => Sides.Right,
        "top" => Sides.Top,
        "bottom" => Sides.Bottom,
        _ => throw new CliError($"--open takes left, right, top and bottom, separated by commas: {Text.Quote(side)}"),
    });
}

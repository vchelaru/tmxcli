namespace TmxCli.Commands;

/// <summary>Paints and erases terrain of any shape.</summary>
static class PaintCommand
{
    public static readonly EditCommand Command = new("paint", "terrain to-layer box erase draw at profile down-to open", "", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var tiles = TerrainTiles.Stored(map, args.Require("terrain"), args.Get("to-layer"));
        var drawing = new TerrainDrawing(map) { Open = SidesOf(args, "open") };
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

    public static Sides SidesOf(Arguments args, string option) => (args.Get(option)?.Split(',') ?? []).Aggregate(Sides.None, (all, side) => all | side switch
    {
        "left" => Sides.Left,
        "right" => Sides.Right,
        "top" => Sides.Top,
        "bottom" => Sides.Bottom,
        _ => throw new CliError($"--{option} takes left, right, top and bottom, separated by commas: {Text.Quote(side)}"),
    });
}

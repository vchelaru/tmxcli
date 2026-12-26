namespace TmxCli.Commands;

/// <summary>The commands that work on whole blocks of terrain.</summary>
static class BlockCommands
{
    public static readonly EditCommand Block = new("block", "like from box layer to-layer open", "no-join", Paint);
    public static readonly EditCommand Cut = new("cut", "like from box layer to-layer", "", CutOut);
    public static readonly EditCommand Move = new("move", "box to like from layer under open", "no-join", MoveBlock);

    static string Paint(TmxMap map, Arguments args, MapEditor editor)
    {
        var box = CellBox.Parse(map, args.Require("box"));
        var painter = new BlockPainter(map, Examples(map, args));
        painter.Paint(box, OpenSides(args), !args.Has("no-join"));
        return painter.Save(editor);
    }

    static string CutOut(TmxMap map, Arguments args, MapEditor editor)
    {
        var box = CellBox.Parse(map, args.Require("box"));
        var painter = new BlockPainter(map, Examples(map, args), isCut: true);
        painter.Cut(box, args.Get("to-layer"));
        return painter.Save(editor);
    }

    static string MoveBlock(TmxMap map, Arguments args, MapEditor editor)
    {
        var box = CellBox.Parse(map, args.Require("box"));
        var to = args.Require("to");
        if (to.Split(',').Length == 2) to += $",{box.Width},{box.Height}";
        var next = CellBox.Parse(map, to);
        var block = new BlockExample(map, box, map, args.GetAll("layer")?.ToArray(), null);
        var painter = new BlockPainter(map, [block, .. args.Has("like") ? Examples(map, args, block.Layers[0].Layer) : []]);
        painter.TakeAway(box, args.Get("under") is { } under ? new TmxMap(under) : null, next);
        painter.Paint(next, OpenSides(args), !args.Has("no-join"));
        var objects = map.Objects.Where(o => o.Bounds is var (left, top, right, bottom) && right > box.Left * map.TileWidth && left < box.Right * map.TileWidth
            && bottom >= box.Top * map.TileHeight && top < box.Bottom * map.TileHeight).Select(o => $"{o.Id}").ToArray();
        return painter.Save(editor) + (objects.Length == 0 ? "" : $"\nobjects on or in the old place were not moved: {string.Join(", ", objects)}");
    }

    static BlockExample[] Examples(TmxMap map, Arguments args, string? artLayer = null)
    {
        if (!args.Has("like")) throw new CliError("--like is required: the box of a block to paint like");
        var source = args.Get("from") is { } from ? CopyCommand.ReadSource(map, from) : map;
        return [.. args.GetAll("like")!.Select(like => new BlockExample(source, CellBox.Parse(source, like, "like"), map, args.GetAll("layer")?.ToArray(), artLayer ?? args.Get("to-layer")))];
    }

    static Sides OpenSides(Arguments args) => (args.Get("open") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Aggregate(Sides.None, (all, side) => all | side switch
    {
        "left" => Sides.Left,
        "right" => Sides.Right,
        "top" => Sides.Top,
        "bottom" => Sides.Bottom,
        _ => throw new CliError($"--open takes left, right, top and bottom, separated by commas: {side}"),
    });
}

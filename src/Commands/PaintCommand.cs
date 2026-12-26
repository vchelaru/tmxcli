namespace TmxCli.Commands;

/// <summary>Paints and erases terrain of any shape.</summary>
static class PaintCommand
{
    public static readonly EditCommand Command = new("paint", "terrain like from layer to-layer box erase draw at", "", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var how = args.OneOf("terrain", "like");
        if (how == "terrain" && args.Has("layer")) throw new CliError("--layer names the layer of a --like example; the layer to paint on is --to-layer");
        var drawing = new TerrainDrawing(map);
        foreach (var box in args.GetAll("box") ?? []) drawing.Fill(CellBox.Parse(map, box), '#');
        foreach (var box in args.GetAll("erase") ?? []) drawing.Fill(CellBox.Parse(map, box, "erase"), '-');
        if (args.Has("draw") != args.Has("at")) throw new CliError("--draw and --at x,y go together: the drawing, and the cell of its top left character");
        if (args.Get("draw") is { } text)
        {
            var (x, y) = CellBox.ParsePair(args.Get("at")!);
            drawing.Draw(text, x, y);
        }
        if (drawing.Cells.Count == 0) throw new CliError("give the shape: --draw <rows> --at x,y, --box x,y,w,h or --erase x,y,w,h");

        var source = args.Get("from") is { } from ? CopyCommand.ReadSource(map, from) : map;
        var tiles = how == "terrain" ? TerrainTiles.Stored(map, args.Get("terrain")!, source, args.Get("to-layer"))
            : TerrainTiles.Learned(map, source, [.. args.GetAll("like")!.Select(b => CellBox.Parse(source, b, "like"))], [], args.Get("layer"), args.Get("to-layer"));
        return TerrainPainter.Paint(map, tiles, drawing, editor);
    }
}

namespace TmxCli.Commands;

static class CheckCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("check", argv, 1, "box engine type");
        var map = new TmxMap(args.Positional[0]);
        var box = args.Get("box") is { } area ? CellBox.Parse(map, area) : map.Whole;
        var rule = CollisionRule.For(map.File, args.Get("engine"));
        var collision = new Collision(map, rule.Engine, Collision.ParseTypes(args, map));
        var terrain = new Terrain(map, collision);

        var cells = (from y in Enumerable.Range(box.Top, box.Height) from x in Enumerable.Range(box.Left, box.Width) select y * map.Width + x).ToArray();
        var open = cells.Where(i => terrain.Types[i] == "" && terrain.TopAt(i) is var (layer, tile) && terrain.IsTerrain(layer, tile) && !terrain.IsInsideOfPlatform(i)).ToArray();
        var invisible = cells.Where(i => terrain.Types[i] != "" && terrain.ArtLayers.All(l => l.Gids[i] is 0 || terrain.IsScenery(l, l.Gids[i]))).ToArray();

        var output = new List<string>();
        if (open.Length > 0) output.Add($"terrain without collision: {open.Length} cells");
        foreach (var group in open.GroupBy(i => terrain.TopAt(i)!.Value))
        {
            output.Add($" {Text.Quote(group.Key.Layer.Name)} {map.TileName(group.Key.Tile)} x{group.Count()}");
            output.AddRange(CellList.Lines(map.Width, [.. group]));
        }
        if (invisible.Length > 0) output.Add($"collision without terrain: {invisible.Length} cells");
        output.AddRange(CellList.Lines(map.Width, [.. invisible]));
        if (output.Count == 0) output.Add("art and collision agree");
        return string.Join("\n", [.. output, $"{rule}", .. collision.ObjectWarning(), .. collision.LeftOut(map.Layers)]);
    }
}

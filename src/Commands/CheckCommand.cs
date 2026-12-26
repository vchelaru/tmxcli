namespace TmxCli.Commands;

static class CheckCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("check", argv, 1, "box engine type against");
        var map = new TmxMap(args.Positional[0]);
        var box = args.Get("box") is { } area ? CellBox.Parse(map, area) : map.Whole;
        var rule = CollisionRule.For(map.File, args.Get("engine"));
        var (terrain, collision, open, invisible, inside) = Find(map);

        var output = new List<string>();
        if (args.Get("against") is { } file)
        {
            var old = new TmxMap(file);
            var (before, was) = (Find(old), new Alignment(map, old));
            var count = open.Count + invisible.Count + inside.Count;
            open.RemoveAll(i => was.Before(i % map.Width, i / map.Width).Any(before.Open.Contains));
            invisible.RemoveAll(i => was.Before(i % map.Width, i / map.Width).Any(before.Invisible.Contains));
            inside.RemoveAll(i => was.Before(i % map.Width, i / map.Width).Any(before.Inside.Contains));
            output.Add($"new since {file}: {open.Count + invisible.Count + inside.Count} cells; {count - open.Count - invisible.Count - inside.Count} others were like this before, or continue what was");
        }
        else if (open.Count + invisible.Count + inside.Count == 0) output.Add("art and collision agree");
        if (open.Count > 0) output.Add($"terrain without collision: {open.Count} cells");
        foreach (var group in open.GroupBy(i => terrain.TopAt(i)!.Value))
        {
            output.Add($" {Text.Quote(group.Key.Layer.Name)} {map.TileName(group.Key.Tile)} x{group.Count()}");
            output.AddRange(CellList.Lines(map.Width, [.. group]));
        }
        if (invisible.Count > 0) output.Add($"collision without terrain: {invisible.Count} cells");
        output.AddRange(CellList.Lines(map.Width, invisible));
        foreach (var kind in inside.GroupBy(i => terrain.Types[i]))
        {
            output.Add($"{kind.Key} inside terrain: {kind.Count()} cells. Elsewhere it is only at the top");
            output.AddRange(CellList.Lines(map.Width, [.. kind]));
        }
        return string.Join("\n", [.. output, $"{rule}", .. collision.ObjectWarning(), .. collision.LeftOut(map.Layers)]);

        (Terrain Terrain, Collision Collision, List<int> Open, List<int> Invisible, List<int> Inside) Find(TmxMap at)
        {
            var collision = new Collision(at, rule.Engine, Collision.ParseTypes(args, map));
            var terrain = new Terrain(at, collision);
            var part = at == map ? box : at.Whole;
            var cells = BlockPainter.CellsOf(part).Select(c => c.Y * at.Width + c.X).Order().ToArray();
            return (terrain, collision,
                [.. cells.Where(i => terrain.Types[i] == "" && terrain.TopAt(i) is var (layer, tile) && terrain.IsTerrain(layer, tile) && !terrain.IsInsideOfPlatform(i))],
                [.. cells.Where(i => terrain.Types[i] != "" && terrain.ArtLayers.All(l => l.Gids[i] is 0 || terrain.IsScenery(l, l.Gids[i])))],
                [.. terrain.TopKindInside().Where(cells.Contains)]);
        }
    }
}

namespace TmxCli.Commands;

static class CheckCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("check", argv, 1, "box engine type against max-step max-gap as");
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
        return string.Join("\n", [.. output, .. Jumps(), $"{rule}", .. collision.ObjectWarning(), .. collision.LeftOut(map.Layers)]);

        // What the collision asks of someone who walks and jumps.
        IEnumerable<string> Jumps()
        {
            var given = args.GetAll("as") ?? [];
            var shapes = new Collision(map, rule.Engine, [.. Collision.ParseTypes(args, map), .. given.Select(GroundTypes.Parse).Where(g => g.Kind is Ground.Solid or Ground.OneWay).Select(g => g.Type)]).Of(map.Layers.Select(l => new CollisionLayer(l, false)));
            var named = Enumerable.Range(0, shapes.Length).Select(i => map.Layers.Where(l => l.Gids[i] != 0).Select(l => map.TypeOf(l.Gids[i])).Concat(shapes[i].Select(s => s.Type)).OfType<string>().Where(t => t != "").ToHashSet()).ToArray();
            foreach (var (type, _) in given.Select(GroundTypes.Parse)) if (!map.Tilesets.Any(t => t.Details.Types.ContainsValue(type))) map.GidsOfType(type);
            var types = new GroundTypes(named.SelectMany(n => n).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count()), [.. shapes.SelectMany(s => s).Select(s => s.Type)], given);
            var footing = new Footing(map, shapes, types, i => named[i].Any(t => types[t] == Ground.Ladder));
            var (maxStep, maxGap) = (Limit("max-step"), Limit("max-gap"));

            var steps = footing.Steps(0, true, IsInBox);
            yield return $"highest step up: {Most(steps)}";
            if (maxStep is { } high) foreach (var line in Beyond("steps up", "higher", high, footing.Steps(high, false, IsInBox))) yield return line;
            // What has to be jumped anywhere in the map can be jumped over a gap too.
            var needed = args.Has("box") ? footing.Steps(0, true, _ => true) : steps;
            var highest = needed.Count == 0 ? 0 : needed[0].Cells;
            yield return $"widest gap: {Most(footing.Gaps(highest, 0, true, IsInBox))}";
            if (maxGap is { } wide) foreach (var line in Beyond("gaps", "wider", wide, footing.Gaps(highest, wide, false, IsInBox))) yield return line;
            if (footing.Borders.Count > 0) yield return $"  not counted as steps: the walls at the map's sides, up to {string.Join(" and ", footing.Borders.Select(b => $"{b.X},{b.Y}"))}";
            if (types.Description != "") yield return $"  read as {types.Description}";
        }

        bool IsInBox((int X, int Y) cell) => cell.X >= box.Left && cell.X < box.Right && cell.Y >= box.Top && cell.Y < box.Bottom;

        double? Limit(string option) => args.Get(option) is not { } text ? null : Num.TryParse(text) is { } n and >= 0 ? n : throw new CliError($"--{option} takes a number of cells: {text}");

        static string Most(List<Jump> jumps) => jumps.Count == 0 ? "none" : $"{Size(jumps[0].Cells)}, {string.Join("; ", jumps.Take(5).Select(Describe))}{(jumps.Count > 5 ? $"; and {jumps.Count - 5} more" : "")}";

        static IEnumerable<string> Beyond(string what, string more, double limit, List<Jump> jumps) =>
            jumps.Select(j => $"  {Size(j.Cells)}, {Describe(j)}").Prepend($"{what} {more} than {Size(limit)}: {jumps.Count}");

        static string Describe(Jump jump) => $"from {jump.From.X},{jump.From.Y} to {jump.To.X},{jump.To.Y}{(jump.Cells < jump.Whole ? $" ({Num.Format(jump.Whole)} without platforms, ladders or a way around)" : "")}";

        static string Size(double cells) => $"{Num.Format(cells)} {(cells == 1 ? "cell" : "cells")}";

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

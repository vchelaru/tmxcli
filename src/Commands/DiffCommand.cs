namespace TmxCli.Commands;

static class DiffCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("diff", argv, 2);
        var (a, b) = (new TmxMap(args.Positional[0]), new TmxMap(args.Positional[1]));
        if (a.Width != b.Width || a.Height != b.Height) throw new CliError($"the maps differ in size: {a.Width}x{a.Height} and {b.Width}x{b.Height}");
        // Layers are matched by name, so a name used twice is an error.
        foreach (var map in new[] { a, b }) foreach (var layer in map.Layers) map.FindLayer(layer.Name);

        var output = new List<string>();
        foreach (var layer in a.Layers)
        {
            if (b.Layers.FirstOrDefault(l => l.Name == layer.Name) is not { } other) { output.Add($"{Text.Quote(layer.Name)} only in {a.File}"); continue; }
            var changes = Enumerable.Range(0, layer.Gids.Length)
                .Select(i => (Cell: i, Old: a.TileName(layer.Gids[i]), New: b.TileName(other.Gids[i])))
                .Where(c => c.Old != c.New).ToArray();
            if (changes.Length == 0) continue;
            output.Add($"{Text.Quote(layer.Name)} {changes.Length} cells differ, bounds {CellList.Bounds(a.Width, [.. changes.Select(c => c.Cell)])}");
            foreach (var kind in changes.GroupBy(c => $"{c.Old} -> {c.New}", c => c.Cell))
            {
                output.Add($" {kind.Key} x{kind.Count()}");
                output.AddRange(CellList.Lines(a.Width, [.. kind]));
            }
        }
        foreach (var layer in b.Layers)
            if (!a.Layers.Any(l => l.Name == layer.Name)) output.Add($"{Text.Quote(layer.Name)} only in {b.File}");
        return output.Count == 0 ? "all cells are the same" : string.Join("\n", output);
    }
}

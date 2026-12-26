namespace TmxCli.Commands;

/// <summary>Inserts columns or rows that continue what is beside them.</summary>
static class InsertCommand
{
    public static readonly EditCommand Command = new("insert", "columns rows at", "", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var axis = args.OneOf("columns", "rows");
        var isColumns = axis == "columns";
        var count = WholeNumber(axis, 1, 10000);
        // Lines run across the new cells: a line is a row when columns are inserted.
        var (length, lines) = isColumns ? (map.Width, map.Height) : (map.Height, map.Width);
        var at = WholeNumber("at", 0, length);
        var lineName = isColumns ? "rows" : "columns";

        var place = new Places(map, isColumns, count);
        var fills = place.FillAt(at);
        var (width, height) = isColumns ? (map.Width + count, map.Height) : (map.Width, map.Height + count);
        editor.SetAttribute(map.Element, isColumns ? "width" : "height", $"{length + count}", MapEditor.MapOrder);
        for (var l = 0; l < map.Layers.Length; l++)
        {
            var gids = new uint[width * height];
            for (var line = 0; line < lines; line++)
            {
                var old = place.LineOf(map.Layers[l], line);
                uint[] cells = [.. old[..at], .. fills[l][line].Cells, .. old[at..]];
                for (var i = 0; i < cells.Length; i++) gids[isColumns ? line * width + i : i * width + line] = cells[i];
            }
            editor.SetAttribute(map.Layers[l].Element, isColumns ? "width" : "height", $"{length + count}", MapEditor.LayerOrder);
            editor.WriteCells(map.Layers[l], gids, width);
        }

        var size = isColumns ? map.TileWidth : map.TileHeight;
        var (moved, crossing) = (0, new List<int>());
        foreach (var o in map.Objects)
        {
            var (start, end) = isColumns ? (o.Bounds.Left, o.Bounds.Right) : (o.Bounds.Top, o.Bounds.Bottom);
            if (start < at * size) { if (end > at * size) crossing.Add(o.Id); continue; }
            moved++;
            editor.MoveObject(o, isColumns ? count * size : 0, isColumns ? 0 : count * size);
        }

        var output = new List<string> { $"{map.Width}x{map.Height} -> {width}x{height}: {count} {axis} at {at}, which continue the pattern beside them" };
        if (Places.Unknown(fills) > 0)
        {
            output.Add($"couldn't continue these, since they don't repeat at {at}; the new cells there are empty, or like the cell before them where the layer has no gaps. Check them:");
            output.AddRange(Problems(Problem.Unknown));
        }
        if (map.Objects.Length > 0) output.Add($"{moved} of {map.Objects.Length} objects moved along");
        if (crossing.Count > 0) output.Add($"objects that cross the place stay where they are: {string.Join(", ", crossing)}");
        var seams = fills.SelectMany(f => f).Where(f => f.Problem == Problem.Seam).Select(f => f.Period).Distinct().Order().ToArray();
        if (seams.Length > 0)
        {
            var step = seams.Aggregate((a, b) => a / Divisor(a, b) * b);
            output.Add($"these don't line up after the new {axis}, since their pattern repeats every {string.Join(" or ", seams)} {axis}; insert a multiple of {step} instead:");
            output.AddRange(Problems(Problem.Seam));
        }
        foreach (var kind in new[] { Problem.EndsBefore, Problem.EndsAfter })
            if (Problems(kind).ToArray() is { Length: > 0 } ends)
                output.AddRange([$"something ends at {at} in these; the new cells continue what is {(kind == Problem.EndsBefore ? "before" : "after")} it:", .. ends]);
        var lacking = map.Layers.Zip(fills).SelectMany(p => LackingRows(p.First, p.Second)).ToArray();
        if (lacking.Length > 0) output.AddRange([$"the new {axis} lack tiles that are on both sides of them in these {lineName}; copy them in if they should go on:", .. lacking]);
        var cut = CutPieces.At(map, isColumns, at);
        if (cut.Length > 0) output.AddRange([$"the new {axis} go through these, which are longer now; look at them, or insert somewhere else:", .. cut.Select(c => $"  {c}")]);
        var repeated = at == 0 || at == length ? [] : place.Repeated(at, fills);
        if (repeated.Length > 0) output.AddRange([$"these end at {at} and the new {axis} repeat their end; insert somewhere else, or clear it away:", .. repeated.Select(c => $"  {c}")]);
        if (place.Open(at, fills) is > 0 and var open)
        {
            var better = place.Best(Math.Max(1, at - 32), Math.Min(length - 1, at + 32), at);
            if (better.Open < Math.Min(open, Places.Cut)) output.Insert(1, $"--at {better.At} would {(better.Open == 0 ? "continue everything" : $"leave only {better.Open} {lineName} open")} and neither go through a thing or patch nor repeat one");
        }
        // What only ends beside the place, or is missing in the new cells, is right as it is unless more of it is wanted.
        if (Places.Unknown(fills) == 0 && seams.Length == 0 && crossing.Count == 0 && cut.Length == 0 && repeated.Length == 0 && output.Any(o => o.StartsWith("  ", StringComparison.Ordinal)))
            output.Insert(1, "nothing needs to be fixed: nothing is cut or repeated and every pattern goes on. The lists below only name what stands beside the place, in case you want more of it");
        return string.Join("\n", output);

        int WholeNumber(string option, int least, int most) => int.TryParse(args.Require(option), out var n) && n >= least && n <= most ? n
            : throw new CliError($"--{option} takes a whole number from {least} to {most}: {args.Get(option)}");

        IEnumerable<string> LackingRows(Layer layer, Filled[] filled)
        {
            // Those that couldn't be continued are listed already.
            var rows = Enumerable.Range(0, lines).Where(i => filled[i].Problem != Problem.Unknown).Select(i => (Line: i, Tiles: Pattern.Lacking(place.LineOf(layer, i), at, filled[i].Cells))).Where(r => r.Tiles.Length > 0).ToArray();
            var tiles = rows.SelectMany(r => r.Tiles).Distinct().ToArray();
            if (rows.Length > 0) yield return $"  {Text.Quote(layer.Name)} {lineName} {CellList.Runs(rows.Select(r => r.Line))}: {string.Join(", ", tiles.Take(4).Select(map.TileName))}{(tiles.Length > 4 ? $" and {tiles.Length - 4} more" : "")}";
        }

        IEnumerable<string> Problems(Problem kind) => map.Layers.Zip(fills).Select(p => (p.First.Name, Lines: Enumerable.Range(0, lines).Where(i => p.Second[i].Problem == kind).ToArray()))
            .Where(p => p.Lines.Length > 0).Select(p => $"  {Text.Quote(p.Name)} {lineName} {CellList.Runs(p.Lines)}");
    }

    static int Divisor(int a, int b) => b == 0 ? a : Divisor(b, a % b);

    public enum Problem { None, Seam, EndsBefore, EndsAfter, Unknown }

    /// <param name="IsApart">Whether it follows the other side than the rest, so that an edge across the lines may be crooked.</param>
    public record struct Filled(uint[] Cells, int Period, Problem Problem, bool IsApart = false);

    /// <summary>What an insert does at each place.</summary>
    public class Places(TmxMap map, bool isColumns, int count)
    {
        readonly int length = isColumns ? map.Width : map.Height, lines = isColumns ? map.Height : map.Width, size = isColumns ? map.TileWidth : map.TileHeight;

        /// <summary>How many lines that can't be continued are as bad as one thing that is cut or repeated.</summary>
        public const int Cut = 1000;

        /// <summary>The place with the least to repair, and of those the closest to another.</summary>
        public (int At, int Open) Best(int first, int last, int near) => Enumerable.Range(first, Math.Max(0, last - first + 1)).Select(p => (At: p, Open: Open(p, FillAt(p))))
            .OrderBy(p => p.Open).ThenBy(p => Math.Abs(p.At - near)).FirstOrDefault((At: near, Open: int.MaxValue));

        // How much there is to repair after an insert there. Cutting or repeating a thing is worse than anything that can't be continued.
        public int Open(int place, Filled[][] filled) => Unknown(filled) + filled.Sum(f => f.Count(c => c.IsApart)) + Cut * (Crossing(place) + CutPieces.At(map, isColumns, place).Length + Repeated(place, filled).Length);

        public string[] Repeated(int place, Filled[][] filled) => CutPieces.Repeated(map, isColumns, place, (layer, line) => filled[layer][line].Cells);

        int Crossing(int place) => map.Objects.Count(o => isColumns ? o.Bounds.Left < place * size && o.Bounds.Right > place * size : o.Bounds.Top < place * size && o.Bounds.Bottom > place * size);

        public uint[] LineOf(Layer layer, int line) => isColumns ? layer.Gids[(line * map.Width)..((line + 1) * map.Width)] : [.. Enumerable.Range(0, map.Height).Select(y => layer.Gids[y * map.Width + line])];

        // By layer and line.
        public Filled[][] FillAt(int place)
        {
            var all = map.Layers.Select(_ => new Filled[lines]).ToArray();
            var ends = new List<(int Layer, int Line, uint[] Cells, Pattern.Fill? Before, Pattern.Fill? After)>();
            for (var line = 0; line < lines; line++)
                for (var l = 0; l < map.Layers.Length; l++)
                {
                    var cells = LineOf(map.Layers[l], line);
                    if (Pattern.Between(cells, place, count) is { } fill) all[l][line] = new(fill.Cells, fill.Period, fill.IsSeam ? Problem.Seam : Problem.None);
                    else ends.Add((l, line, cells, Pattern.Beside(cells, place, count, before: true), Pattern.Beside(cells, place, count, before: false)));
                }
            // Something ends here. All lines and layers follow the same side, so that it stays straight and art and collision stay together.
            var isAfter = ends.Count(e => e.After != null) > ends.Count(e => e.Before != null);
            foreach (var (l, line, cells, before, after) in ends)
            {
                // A line without gaps can't stay empty, so the other side is better than nothing.
                var takesAfter = (isAfter ? after : before) != null || !Pattern.IsFilled(cells, place) ? isAfter : !isAfter;
                all[l][line] = (takesAfter ? after : before) is { } fill ? new(fill.Cells, fill.Period, place == 0 || place == length ? Problem.None : takesAfter ? Problem.EndsAfter : Problem.EndsBefore, takesAfter != isAfter)
                    : new([.. Enumerable.Repeat(Pattern.IsFilled(cells, place) ? cells[place - 1] : 0, count)], 1, Problem.Unknown);
            }
            return all;
        }

        public static int Unknown(Filled[][] fills) => fills.Sum(f => f.Count(c => c.Problem == Problem.Unknown));
    }
}

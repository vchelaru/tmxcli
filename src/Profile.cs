namespace TmxCli;

/// <summary>The surface of ground from left to right in words, such as "flat 4, up 2 over 8, flat 3, down 1", drawn as cells.</summary>
static class Profile
{
    const string Form = "flat <wide>, gap <wide>, up <high>, down <high>, up <high> over <wide> and down <high> over <wide>, separated by commas";

    /// <param name="left">The first column.</param>
    /// <param name="top">The row of the ground's top cells at the start.</param>
    /// <param name="last">The row down to which the ground is filled.</param>
    /// <param name="isGround">Whether a cell has this terrain already. Where it is higher than the surface or in a gap, it goes.</param>
    /// <returns>The cells that are cleared, and those of this terrain that hang above the surface and stay.</returns>
    public static (int[] Cleared, int[] Left) Draw(TerrainDrawing drawing, TmxMap map, string text, int left, int top, int last, Func<int, bool> isGround)
    {
        var (x, y) = (left, top);
        var (cleared, hanging) = (new List<int>(), new List<int>());
        foreach (var step in text.Split(',', StringSplitOptions.TrimEntries))
        {
            var words = step.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var numbers = words.Where((_, i) => i % 2 == 1).Select(w => int.TryParse(w, out var n) && n > 0 ? n : throw Unknown()).ToArray();
            switch (words)
            {
                case ["flat", _]:
                    for (var i = 0; i < numbers[0]; i++) Ground(x++, y);
                    break;
                case ["gap", _]:
                    for (var i = 0; i < numbers[0]; i++, x++)
                    {
                        CheckIsInMap(x, y);
                        for (var row = y; row <= last; row++) Clear(x, row);
                        ClearAbove(x, y);
                    }
                    break;
                case ["up", _]:
                    y -= numbers[0];
                    break;
                case ["down", _]:
                    y += numbers[0];
                    break;
                case ["up" or "down", _, "over", _]:
                    var (high, wide) = (numbers[0], numbers[1]);
                    if (wide % high != 0 && high % wide != 0) throw new CliError($"--profile: {Text.Quote(step)} has no steady slope in whole cells; {Enumerable.Range(1, wide).Last(w => w % high == 0 || high % w == 0)} or {Enumerable.Range(wide, high).First(w => w % high == 0 || high % w == 0)} wide has one");
                    // Each column has one slope cell, or several above each other when it is steep.
                    var (across, tall) = (Math.Max(1, wide / high), Math.Max(1, high / wide));
                    for (var i = 0; i < wide; i++)
                    {
                        var isUp = words[0] == "up";
                        var level = isUp ? y - i / across * tall : y + i / across * tall;
                        for (var t = 0; t < tall; t++) Put(x, isUp ? level - 1 - t : level + t, isUp ? '/' : '\\');
                        ClearAbove(x, isUp ? level - tall : level);
                        Ground(x++, isUp ? level : level + tall, isSlope: true);
                    }
                    y += words[0] == "up" ? -high : high;
                    break;
                default:
                    throw Unknown();
            }

            CliError Unknown() => new($"--profile has {Text.Quote(step)}; it takes {Form}");

            void Ground(int column, int from, bool isSlope = false)
            {
                if (from > last) throw new CliError($"--profile: at {Text.Quote(step)} the ground is at row {from}, below row {last}, down to which it is filled");
                for (var row = from; row <= last; row++) Put(column, row, '#');
                if (!isSlope) ClearAbove(column, from);
            }

            // Up to where the ground ends. What hangs above it, such as a platform or a ceiling, stays.
            void ClearAbove(int column, int surface)
            {
                var row = surface - 1;
                for (; row >= 0 && isGround(row * map.Width + column); row--) Clear(column, row);
                if (row >= 0) drawing.Unknown.Add(row * map.Width + column);
                hanging.AddRange(Enumerable.Range(0, Math.Max(0, row)).Select(r => r * map.Width + column).Where(isGround));
            }

            void Clear(int column, int row)
            {
                var cell = row * map.Width + column;
                if (!isGround(cell)) { drawing.Unknown.Add(cell); return; }
                drawing.Cells[cell] = '-';
                cleared.Add(cell);
            }

            void CheckIsInMap(int column, int row)
            {
                if (column < 0 || row < 0 || column >= map.Width || row >= map.Height) throw new CliError($"--profile: {Text.Quote(step)} reaches {column},{row}, outside the {map.Width}x{map.Height} map; it starts at {left},{top}");
            }

            void Put(int column, int row, char what)
            {
                CheckIsInMap(column, row);
                drawing.Cells[row * map.Width + column] = what;
            }
        }
        return ([.. cleared.Distinct().Order()], [.. hanging.Distinct().Order()]);
    }
}

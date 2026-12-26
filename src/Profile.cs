namespace TmxCli;

/// <summary>The surface of ground from left to right in words, such as "flat 4, up 2 over 8, flat 3, down 1", drawn as cells.</summary>
static class Profile
{
    const string Form = "flat <wide>, gap <wide>, up <high>, down <high>, up <high> over <wide> and down <high> over <wide>, separated by commas";

    /// <param name="left">The first column.</param>
    /// <param name="top">The row of the ground's top cells at the start.</param>
    /// <param name="last">The row down to which the ground is filled.</param>
    public static void Draw(TerrainDrawing drawing, TmxMap map, string text, int left, int top, int last)
    {
        var (x, y) = (left, top);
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
                    x += numbers[0];
                    break;
                case ["up", _]:
                    y -= numbers[0];
                    break;
                case ["down", _]:
                    y += numbers[0];
                    break;
                case ["up" or "down", _, "over", _]:
                    var (high, wide) = (numbers[0], numbers[1]);
                    if (wide % high != 0 && high % wide != 0) throw new CliError($"--profile: {Text.Quote(step)} has no steady slope in whole cells; {wide / high * high + high} or {(wide > high ? $"{wide / high * high}" : $"{high}")} wide has one");
                    // Each column has one slope cell, or several above each other when it is steep.
                    var (across, tall) = (Math.Max(1, wide / high), Math.Max(1, high / wide));
                    for (var i = 0; i < wide; i++)
                    {
                        var isUp = words[0] == "up";
                        var level = isUp ? y - i / across * tall : y + i / across * tall;
                        for (var t = 0; t < tall; t++) Put(x, isUp ? level - 1 - t : level + t, isUp ? '/' : '\\');
                        Ground(x++, isUp ? level : level + tall);
                    }
                    y += words[0] == "up" ? -high : high;
                    break;
                default:
                    throw Unknown();
            }

            CliError Unknown() => new($"--profile has {Text.Quote(step)}; it takes {Form}");

            void Ground(int column, int from)
            {
                if (from > last) throw new CliError($"--profile: at {Text.Quote(step)} the ground is at row {from}, below row {last}, down to which it is filled");
                for (var row = from; row <= last; row++) Put(column, row, '#');
            }

            void Put(int column, int row, char what)
            {
                if (column < 0 || row < 0 || column >= map.Width || row >= map.Height) throw new CliError($"--profile: {Text.Quote(step)} reaches {column},{row}, outside the {map.Width}x{map.Height} map; it starts at {left},{top}");
                drawing.Cells[row * map.Width + column] = what;
            }
        }
    }
}

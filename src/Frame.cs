using TmxCli.Commands;

namespace TmxCli;

/// <summary>What a new map takes over from the one it is like: whole layers, such as a background, and the solid border.</summary>
class Frame
{
    /// <summary>The share of a line that has collision when it is a wall, floor or ceiling along the edge.</summary>
    const double Solid = 0.6;

    readonly TmxMap source;
    readonly HashSet<Layer> whole;
    /// <summary>How many lines the border has at each side.</summary>
    readonly int left, top, right, bottom;

    public Frame(TmxMap source, IEnumerable<string> layers, Sides sides)
    {
        (this.source, whole) = (source, [.. layers.Select(source.FindLayer)]);
        if (sides == Sides.None) return;
        var types = new Terrain(source, new Collision(source, CollisionRule.For(source.File, null).Engine, [])).Types;
        (left, right) = (Thickness(source.Width, source.Height, (x, y) => types[y * source.Width + x]), Thickness(source.Width, source.Height, (x, y) => types[y * source.Width + source.Width - 1 - x]));
        (top, bottom) = (Thickness(source.Height, source.Width, (y, x) => types[y * source.Width + x]), Thickness(source.Height, source.Width, (y, x) => types[(source.Height - 1 - y) * source.Width + x]));
        (left, top, right, bottom) = (Kept(Sides.Left, left), Kept(Sides.Top, top), Kept(Sides.Right, right), Kept(Sides.Bottom, bottom));
        if (left + top + right + bottom == 0) throw new CliError($"{source.File} has no border to keep: at none of these sides is a line of cells that is solid nearly all along");

        int Kept(Sides side, int lines) => sides.HasFlag(side) ? lines : 0;
    }

    /// <summary>From the edge through the first lines that are mostly solid. What is outside of them, such as a forest behind an invisible wall, counts too.</summary>
    static int Thickness(int count, int length, Func<int, int, string> typeAt)
    {
        var near = Enumerable.Range(0, count / 4).ToArray();
        return near.SkipWhile(i => !IsSolid(i)).TakeWhile(IsSolid).Select(i => i + 1).LastOrDefault();

        bool IsSolid(int line) => Enumerable.Range(0, length).Count(i => typeAt(line, i) != "") >= length * Solid;
    }

    /// <summary>The cells of a layer that are kept.</summary>
    public uint[] Kept(Layer layer) => whole.Contains(layer) ? layer.Gids
        : [.. layer.Gids.Select((g, i) => i % source.Width < left || i % source.Width >= source.Width - right || i / source.Width < top || i / source.Width >= source.Height - bottom ? g : 0)];

    /// <summary>Makes a map with only the kept cells longer or shorter between its borders, continuing what is there.</summary>
    /// <returns>The map, and what to print.</returns>
    public (TmxMap Map, string Output) Fit(TmxMap map, int width, int height)
    {
        var output = new List<string>();
        if (whole.Count > 0) output.Add($"kept whole: {string.Join(", ", whole.Select(l => Text.Quote(l.Name)))}");
        if (left + top + right + bottom > 0) output.Add($"kept border: left {left}, top {top}, right {right}, bottom {bottom} cells");
        Resize(true, width, left, right);
        Resize(false, height, top, bottom);
        return (map, string.Join("\n", output));

        void Resize(bool isColumns, int next, int before, int after)
        {
            var (old, name) = (isColumns ? map.Width : map.Height, isColumns ? "columns" : "rows");
            if (next == old) return;
            if (next < before + after) throw new CliError($"--size leaves no room for the border, which takes {before + after} {name}");
            var editor = new MapEditor(map);
            if (next > old)
            {
                var at = new InsertCommand.Places(map, isColumns, next - old).Best(Math.Max(1, before), Math.Min(old - 1, old - after), old / 2).At;
                output.Add(InsertCommand.Command.Edit(map, new Arguments("insert", [$"--{name}", $"{next - old}", "--at", $"{at}"], 0, InsertCommand.Command.WithValue), editor));
            }
            else
            {
                // Where no thing or patch loses a part, and the cells after the cut are the most like those that were there.
                var count = old - next;
                var at = Enumerable.Range(before, next - after - before + 1).OrderBy(p => CutPieces.At(map, isColumns, p).Concat(CutPieces.At(map, isColumns, p + count)).Distinct().Count()).ThenBy(p => p + count < old ? Differences(isColumns, p, p + count) : 0).ThenBy(p => Math.Abs(p - next / 2)).First();
                var (width, height) = isColumns ? (next, map.Height) : (map.Width, next);
                editor.SetAttribute(map.Element, isColumns ? "width" : "height", $"{next}", MapEditor.MapOrder);
                foreach (var layer in map.Layers)
                {
                    editor.SetAttribute(layer.Element, isColumns ? "width" : "height", $"{next}", MapEditor.LayerOrder);
                    editor.WriteCells(layer, [.. layer.Gids.Where((_, i) => (isColumns ? i % map.Width : i / map.Width) is var line && (line < at || line >= at + count))], width);
                }
                output.Add($"{map.Width}x{map.Height} -> {width}x{height}: cut {count} {name} out at {at}");
            }
            map = new(map.File, editor.Apply());
        }

        int Differences(bool isColumns, int a, int b) => map.Layers.Sum(l => Enumerable.Range(0, isColumns ? map.Height : map.Width)
            .Count(i => isColumns ? l.Gids[i * map.Width + a] != l.Gids[i * map.Width + b] : l.Gids[a * map.Width + i] != l.Gids[b * map.Width + i]));
    }
}

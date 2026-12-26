using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class GlueItemTests
{
    readonly string png = NewSmallPath(".png");

    static string Item(string name, double? x, double? y, string contained = "") =>
        $$"""{"InstanceName":"{{name}}","SourceClassType":"Entities\\Things\\Box","InstructionSaves":[{{string.Join(",", new[] { Set("X", x), Set("Y", y) }.Where(s => s != ""))}}],"ContainedObjects":[{{contained}}]}""";

    static string Set(string member, double? value) => value == null ? "" : $$"""{"Member":"{{member}}","Value":{{Num.Format(value.Value)}}}""";

    static string Screen(params string[] items) => Write("\u00EF\u00BB\u00BF" + $$"""{"NamedObjects":[{{string.Join(",", items)}}]}""", ".glsj");

    string[] Legend(string map, string screen, params string[] options) => Cli.Run(["render", map, png, "--glue", screen, .. options]).Split('\n')[2..];

    [Fact]
    public void ListsPlacedItemsWithTheirCells()
    {
        var map = SmallMap("L", 1, 1, 1, 1, 1, 1);
        var screen = Screen(Item("List", null, null, Item("Nested", 5, -3)), Item("OnlyX", 2, null), Item("OnlyY", null, -2), Item("Above", 1, 1));
        Assert.Equal(["  1 Nested Box 2,1", "  2 OnlyX Box 1,0", "  3 OnlyY Box 0,1", "  4 Above Box 0,-1 outside the picture"], Legend(map, screen));
        Assert.Equal("  1 Nested Box 2,1 outside the picture", Legend(map, screen, "--box", "0,0,2,2")[0]);
        Assert.EndsWith("no placed items", Cli.Run("render", map, png, "--glue", Screen(Item("List", null, null))));
    }

    [Fact]
    public void FlagsItemsOnSolidCells()
    {
        // In StandardTileset, tile 0 is SolidCollision. The sample maps' tilesets resolve only from its own folder.
        var level = Level("FieldMap");
        var map = NewPath(level);
        Cli.Run("set", level, map, "--layer", "GameplayLayer", "--box", "30,20,2,1", "--clear");
        Cli.Run("set", map, map, "--layer", "GameplayLayer", "--at", "30,20", "--tile", "StandardTileset:0");
        Assert.Equal(["  1 Solid Box 30,20 ON SolidCollision", "  2 Open Box 31,20"], Legend(map, Screen(Item("Solid", 488, -328), Item("Open", 504, -328))));
    }

    [Fact]
    public void DrawsTheNumberAtThePosition()
    {
        var level = Level("FieldMap");
        Cli.Run("render", level, png);
        var plain = ReadPng(png);
        // The box starts at cell 10,5, so 1's picture position is 100,60.
        Legend(level, Screen(Item("One", 260, -140)), "--box", "10,5,20,10");
        var marked = ReadPng(png);
        var changed = (from y in Enumerable.Range(0, marked.Height) from x in Enumerable.Range(0, marked.Width)
                       where !marked.Data.AsSpan((y * marked.Width + x) * 4, 4).SequenceEqual(plain.Data.AsSpan(((y + 80) * plain.Width + x + 160) * 4, 4))
                       select (x, y)).ToArray();
        Assert.Equal((94, 105, 52, 67), (changed.Min(p => p.x), changed.Max(p => p.x), changed.Min(p => p.y), changed.Max(p => p.y)));
        // The rows of the digit 1, read at the middle of each 2x2 block.
        var rows = Enumerable.Range(0, 5).Select(j => string.Concat(Enumerable.Range(0, 3).Select(i => marked.Data[((55 + j * 2) * marked.Width + 97 + i * 2) * 4] == 255 ? '#' : '.')));
        Assert.Equal([".#.", "##.", ".#.", ".#.", "###"], rows);
    }

    [Theory]
    [InlineData("{\"NamedObjects\":[", "not valid JSON")]
    [InlineData("{}", "not a Glue screen")]
    public void RefusesOtherFiles(string text, string message) =>
        Assert.Contains(message, Assert.Throws<CliError>(() => Legend(SmallMap("L", 1, 1, 1, 1, 1, 1), Write(text, ".glsj"))).Message);
}

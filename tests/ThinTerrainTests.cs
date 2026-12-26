using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>What paint says of places where only the edges of a terrain are, which show hardly any of it.</summary>
public class ThinTerrainTests
{
    const uint Grass = 0x50c040, Sand = 0xf0a080, Dark = 0x306030, Road = 0x404050;

    /// <summary>Sand of which the edge tiles show one pixel of eight, on a map of grass that has a road from row 10 on.</summary>
    /// <param name="around">What the edge tiles have beyond their edge.</param>
    static string MapOf(uint around, bool isFilled = true)
    {
        string[] roles = ["top-left", "top", "top-right", "left", "fill", "right", "bottom-left", "bottom", "bottom-right", "inner-top-left", "inner-top-right", "inner-bottom-left", "inner-bottom-right"];
        var image = Png(15 * 8, 8, (px, y) =>
        {
            var (tile, x) = (px / 8, px % 8);
            if (tile >= 13) return tile == 13 ? Opaque(Grass) : Opaque(Road);
            var role = roles[tile];
            // How far a pixel is inside the edge.
            var (left, right, top, bottom) = (x - 6, 1 - x, y - 6, 1 - y);
            var deep = role.StartsWith("inner-", StringComparison.Ordinal)
                ? Math.Max(role.Contains("left") ? left : right, role.Contains("top") ? top : bottom)
                : new[] { ("left", left), ("right", right), ("top", top), ("bottom", bottom) }.Where(s => role.Contains(s.Item1)).Select(s => s.Item2).DefaultIfEmpty(9).Min();
            return Opaque(deep < 0 ? around : deep == 0 ? Dark : Sand);
        });
        var tileset = Write($"<tileset name=\"t\" tilewidth=\"8\" tileheight=\"8\" tilecount=\"15\" columns=\"15\"><image source=\"{Path.GetFileName(image)}\" width=\"120\" height=\"8\"/></tileset>", ".tsx");
        Cli.Run(["terrain", tileset, tileset, "--name", "Sand", .. roles.SelectMany((r, i) => new[] { "--role", $"{i}={r}" })]);
        var map = NewSmallPath();
        Cli.Run("new-map", map, "--size", "16,16", "--tileset", tileset, "--layer", "Ground");
        if (!isFilled) return map;
        var name = Path.GetFileNameWithoutExtension(tileset);
        Cli.Run("set", map, map, "--layer", "Ground", "--box", "0,0,16,10", "--tile", $"{name}:13");
        Cli.Run("set", map, map, "--layer", "Ground", "--box", "0,10,16,6", "--tile", $"{name}:14");
        // The map has some already.
        Cli.Run("paint", map, map, "--terrain", "Sand", "--box", "12,1,3,3");
        return map;

        static uint Opaque(uint color) => color << 8 | 0xff;
    }

    static string Paint(string map, string at, string draw) => Cli.Run("paint", map, NewSmallPath(), "--terrain", "Sand", "--at", at, "--draw", draw);

    const string Note = "hardly any of the terrain is seen here";

    [Fact]
    public void NamesTheEndsOfAPatchWhereOnlyItsEdgesAre()
    {
        Assert.Contains($"{Note}, since its edge tiles are mostly the ground around it; look, and make it a row or column thicker there or leave it out:\n    5: 3-4,9-10\n    6: 3-4,9-10\n", Paint(MapOf(Grass), "3,4", "..####..|########|########|..####.."));
        // It stands.
        Assert.Contains("\n    3: 5-6\n    4: 5-6\n", Paint(MapOf(Grass), "4,3", ".##.|.##.|####|####|####"));
        // Three rows have a row of plain sand, whose first and last columns are edges too.
        Assert.DoesNotContain(Note, Paint(MapOf(Grass), "3,4", "########|########|########"));
        // A single cell of it is only the tip of the patch.
        Assert.DoesNotContain(Note, Paint(MapOf(Grass), "3,4", ".####.|######|######|.####."));
    }

    [Fact]
    public void TheGroundInAnEdgeTileIsKnownWhereSomethingElseIsBeside() =>
        Assert.Contains(Note, Paint(MapOf(Grass), "3,12", "########|########"));

    [Fact]
    public void EdgesThatAreTheTerrainThemselvesAreNotThin()
    {
        // The same art on an empty layer, and with an edge of a color that the ground doesn't have.
        Assert.DoesNotContain(Note, Paint(MapOf(Grass, isFilled: false), "3,4", "########|########"));
        Assert.DoesNotContain(Note, Paint(MapOf(0xc0c0ff), "3,4", "########|########"));
    }

    [Fact]
    public void ASuggestedShapeHasNoneOfThem()
    {
        // The single cell above has no tile. Two rows would do, but for the sand that isn't seen in them.
        var error = Assert.Throws<CliError>(() => Paint(MapOf(Grass), "3,4", ".####.....|.####.....|##########|########..|.####.....|.####.....")).Message;
        var shape = error[(error.IndexOf("--at ", StringComparison.Ordinal))..].Split('\'');
        Assert.DoesNotContain(Note, Paint(MapOf(Grass), shape[0].Split(' ')[1], shape[1].Trim('\n').Replace('\n', '|')));
    }
}

using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>info, tiles, find, diff and help.</summary>
public class ReadTests
{
    readonly string map = SmallMap("L", 1, 5, 8 | H, 0, 6 | V | D, 3);

    [Fact]
    public void InfoListsLayersObjectGroupsAndProperties()
    {
        var file = Write(MapXml(
            " <properties>\r\n  <property name=\"P\" type=\"int\" value=\"3\"/>\r\n </properties>\r\n" +
            LayerXml("L", [1, 1, 0, 0, 0, 0], " visible=\"0\" locked=\"1\" opacity=\"0.5\" tintcolor=\"#ffffff\"") +
            " <objectgroup id=\"3\" name=\"My G\" visible=\"0\" locked=\"1\" parallaxx=\"2\"><properties><property name=\"Q\">a &amp; b</property></properties><object id=\"1\"/></objectgroup>\r\n"));
        Assert.Equal(string.Join("\n",
            "map 3x2 cells, 2x2 tiles",
            "  P = 3 (int)",
            "tilesets",
            "  one firstgid=1 tiles=4 one.tsx",
            "  two firstgid=5 tiles=4 two.tsx",
            "layers (first is drawn first)",
            "  L cells=2 hidden locked opacity=0.5",
            "  \"My G\" objects=1 hidden locked parallaxx=2 (object group)",
            "    Q = a & b"), Cli.Run("info", file));
    }

    [Fact]
    public void TilesPrintsAGridWithALegend()
    {
        Assert.Equal(string.Join("\n", "x0=0", "0 ABC", "1 .DE",
            "A one:0 Solid x1", "B two:0 x1", "C two:3/H x1", "D two:1/VD x1", "E one:2 Door x1"), Cli.Run("tiles", map, "--layer", "L"));
        Assert.Equal(string.Join("\n", "x0=1", "1 AB", "A two:1/VD x1", "B one:2 Door x1"), Cli.Run("tiles", map, "--layer", "L", "--box", "1,1,2,1"));
        // The most common tile comes first.
        Assert.Equal(string.Join("\n", "x0=0", "0 BAA", "1 ...", "A one:3 x2", "B one:0 Solid x1"), Cli.Run("tiles", SmallMap("L", 1, 4, 4, 0, 0, 0), "--layer", "L"));
    }

    [Fact]
    public void TilesPrintsOneCell()
    {
        Assert.Equal("one:2 Door", Cli.Run("tiles", map, "--layer", "L", "--at", "2,1"));
        Assert.Equal("empty", Cli.Run("tiles", map, "--layer", "L", "--at", "0,1"));
    }

    [Fact]
    public void FindMatchesByTypeAndByTileFlippedOrNot()
    {
        Assert.Equal("L 1 cells, bounds 0,0,1,1\n  0: 0", Cli.Run("find", map, "--type", "Solid"));
        Assert.Equal("L 1 cells, bounds 1,1,1,1\n  1: 1", Cli.Run("find", map, "--tile", "two:1"));
        Assert.Equal("none", Cli.Run("find", map, "--tile", "one:3"));
        Assert.Equal("L 4 cells, bounds 0,0,3,2\n  0: 0-2\n  1: 0", Cli.Run("find", SmallMap("L", 1, 1, 2, 1, 0, 0), "--type", "Solid"));
        Assert.Equal("L 3 cells, bounds 0,0,3,2\n  0: 0,2\n  1: 1", Cli.Run("find", SmallMap("L", 4, 0, 4, 0, 4, 0), "--tile", "one:3"));
    }

    [Fact]
    public void DiffListsChangedCellsAndLayersOnlyOneMapHas()
    {
        var a = Write(MapXml(LayerXml("L", [1, 1, 0, 0, 0, 3]) + LayerXml("Old", new uint[6])));
        var b = Write(MapXml(LayerXml("L", [2, 2, 0, 0, 0, 3 | H]) + LayerXml("New", new uint[6])));
        Assert.Equal(string.Join("\n",
            "L 3 cells differ, bounds 0,0,3,2",
            " one:0 -> one:1 x2", "  0: 0-1",
            " one:2 -> one:2/H x1", "  1: 2",
            $"Old only in {a}", $"New only in {b}"), Cli.Run("diff", a, b));
    }

    [Fact]
    public void HelpCoversEveryCommand()
    {
        foreach (var command in new[] { "info", "tiles", "find", "render", "set", "copy", "layer", "resize", "objects", "object", "batch", "tileset", "tile", "diff", "move", "paint", "insert" })
        {
            Assert.Contains($"\n  {command} ", Cli.Run("--help"));
            Assert.Contains($"\n\nUsage: tmxcli {command} ", Cli.Run(command, "--help"));
            Assert.DoesNotContain("\r", Cli.Run("help", command));
        }
    }
}

using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>move and copy of a box of several layers with objects in it.</summary>
public class MoveTests : LetterMaps
{
    // A tree: treetop ab/de over the player, trunk gh with solid collision, and a rectangle. The ground is k with a road of q.
    static string Tree(string deco = "........../........../.gh......./........../..........") => WithObjects(Map(
        ("Ground", "kkkkkkkkkk/qqqqqqqqqq/kkkkkkkkkk/kkkkkkkkkk/kkkkkkkkkk"),
        ("Deco", deco),
        ("Collision", "XXXXXXXXXX/........../.XX......./........../.........."),
        ("Top", ".ab......./.de......./........../........../..........")),
        "<object id=\"3\" name=\"Shade\" x=\"2.5\" y=\"0.5\" width=\"3\" height=\"3\"/><object id=\"4\" x=\"5\" y=\"1\" width=\"4\" height=\"1\"/>");

    static string WithObjects(string map, string objects)
    {
        File.WriteAllText(map, File.ReadAllText(map).Replace("</map>", $" <objectgroup id=\"7\" name=\"O\">\n  {objects}\n </objectgroup>\n</map>").Replace("nextlayerid=\"9\"", "nextlayerid=\"9\" nextobjectid=\"5\""));
        return map;
    }

    [Fact]
    public void MovesTheFilledCellsOfTheNamedLayersAndLeavesTheObjects()
    {
        var map = Tree(deco: "........../........../.gh.k...../....s...../..........");
        Edit("move", map, "--box 1,0,2,3 --to 3,1 --layer Deco --layer Top");
        // The k is under an empty cell of the box and stays. The s is under a filled one.
        Assert.Equal("........../........../....k...../...gh...../..........", Rows(edited, "Deco"));
        Assert.Equal("........../...ab...../...de...../........../..........", Rows(edited, "Top"));
        Assert.Equal((Rows(map, "Ground"), Rows(map, "Collision")), (Rows(edited, "Ground"), Rows(edited, "Collision")));
        Assert.Equal("Deco: 4 cells changed\nTop: 8 cells changed\nobjects in the box were not moved: 3, 4; \"object --set\" moves one", output);
        // Onto itself.
        Edit("move", map, "--box 1,0,2,2 --to 2,0 --layer Top");
        Assert.Equal("..ab....../..de....../........../........../..........", Rows(edited, "Top"));
    }

    [Fact]
    public void WorksInABatchWithInsert()
    {
        var lines = Write("move --box 1,0,2,2 --to 3,1 --layer Top\ninsert --rows 1 --at 1\nmove --box 3,2,2,2 --to 0,0 --layer Top", ".txt");
        output = Cli.Run("batch", Tree(), edited, "--file", lines);
        Assert.Equal("ab......../de......../........../........../........../..........", Rows(edited, "Top"));
        Assert.StartsWith("line 1: Top: 8 cells changed\n", output);
    }

    [Theory]
    [InlineData("move", "--box 1,0,2,3 --to 6,2", "--layer is required: a layer to move the box on. Repeat for more. Layers: Ground, Deco, Collision, Top")]
    [InlineData("move", "--box 1,0,2,3 --to 9,2 --layer Top", "outside")]
    [InlineData("copy", "--box 1,0,2,3 --to 6,2", "say which layers to copy: --layer <name>, --all-layers or --map-layer <from>=<to>")]
    public void RefusesWhatIsNotStated(string command, string options, string message) => Assert.Contains(message, Error(command, Tree(), options));

    [Fact]
    public void CopyOfLayersNamesTheObjectsItLeaves()
    {
        Edit("copy", Tree(), "--box 1,0,2,3 --to 6,2 --all-layers");
        Assert.Contains("objects in the box were not copied: 3, 4; --objects takes them along", output);
        Edit("copy", Tree(), "--box 1,0,2,3 --to 6,2 --all-layers --objects");
        Assert.Contains("new objects: 5, 6", output);
    }

    [Fact]
    public void PrintsOnlyLayersThatChange()
    {
        Edit("copy", Tree(), "--box 8,2,1,1 --to 8,3 --all-layers");
        Assert.Equal("no cells changed", output);
        Edit("copy", Tree(), "--box 1,2,2,1 --to 8,3 --all-layers");
        Assert.Equal("Deco: 2 cells changed\nCollision: 2 cells changed", output);
    }

    [Fact]
    public void InfoShowsOffsets()
    {
        var map = Tree();
        File.WriteAllText(map, File.ReadAllText(map).Replace("name=\"Deco\"", "name=\"Deco\" offsetx=\"3\" offsety=\"-2\""));
        Assert.Matches("Deco .*offsetx=3 offsety=-2", Cli.Run("info", map));
    }
}

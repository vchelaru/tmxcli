using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>move and copy of things made of several layers and objects.</summary>
public class ThingTests : LetterMaps
{
    // A tree: treetop ab/de over the player, trunk gh with solid collision, and a rectangle. The ground is k with a road of q.
    static string Tree(string deco = "........../........../.gh......./........../..........", string ground = "kkkkkkkkkk/qqqqqqqqqq/kkkkkkkkkk/kkkkkkkkkk/kkkkkkkkkk", string top = "XXXXXXXXXX") => WithObjects(Map(
        ("Ground", ground),
        ("Deco", deco),
        ("Collision", $"{top}/........../.XX......./........../.........."),
        ("Top", ".ab......./.de......./........../........../..........")),
        "<object id=\"3\" name=\"Shade\" x=\"2.5\" y=\"0.5\" width=\"3\" height=\"3\"/><object id=\"4\" x=\"5\" y=\"1\" width=\"4\" height=\"1\"/>");

    static string WithObjects(string map, string objects)
    {
        File.WriteAllText(map, File.ReadAllText(map).Replace("</map>", $" <objectgroup id=\"7\" name=\"O\">\n  {objects}\n </objectgroup>\n</map>").Replace("nextlayerid=\"9\"", "nextlayerid=\"9\" nextobjectid=\"5\""));
        return map;
    }

    [Fact]
    public void MovesAllLayersAndObjectsOfAThingAndLeavesTheGround()
    {
        var map = Tree();
        Edit("move", map, "--box 1,0,2,3 --to 6,2");
        Assert.Equal(Rows(map, "Ground"), Rows(edited, "Ground"));
        Assert.Equal("........../........../......ab../......de../..........", Rows(edited, "Top"));
        Assert.Equal("........../........../........../........../......gh..", Rows(edited, "Deco"));
        // The wall along the top goes on past the box, but the treetop is in front of it, so it isn't the tree's.
        Assert.Equal("XXXXXXXXXX/........../........../........../......XX..", Rows(edited, "Collision"));
        Assert.Contains("id=\"3\" name=\"Shade\" x=\"12.5\" y=\"4.5\"", Bytes(edited));
        Assert.Contains("id=\"4\" x=\"5\" y=\"1\"", Bytes(edited));
        Assert.Contains("took from 1,0,2,3: Deco 2 cells, Top 4 cells, Collision", output);
        Assert.Contains("  Ground 6 cells: ground", output);
        Assert.Contains("  objects 4: only partly in the box", output);
    }

    [Fact]
    public void CopiesAThingWithItsObjects()
    {
        var map = Tree(top: "..........");
        Edit("copy", map, "--box 1,0,2,3 --to 6,2");
        Assert.Equal(".ab......./.de......./......ab../......de../..........", Rows(edited, "Top"));
        Assert.Equal("........../........../.XX......./........../......XX..", Rows(edited, "Collision"));
        Assert.Equal(Rows(map, "Ground"), Rows(edited, "Ground"));
        Assert.Contains("<object id=\"5\" x=\"12.5\" y=\"4.5\" width=\"3\" height=\"3\"/>", Bytes(edited));
        Assert.Contains("nextobjectid=\"6\"", Bytes(edited));
        Assert.Contains("new objects: 5\n", output);
    }

    [Fact]
    public void LeavesALooseTileThatIsElsewhereToo()
    {
        Edit("move", Tree("..s......./......s.../.gh......./........s./.........."), "--box 1,0,2,3 --to 6,2");
        Assert.Equal("..s......./......s.../........../........s./......gh..", Rows(edited, "Deco"));
        Assert.Contains("Deco 1 cells: a single tile that is elsewhere in the map too", output);
    }

    [Fact]
    public void TakesAThingThatTouchesSomethingBiggerOnItsLayer()
    {
        // The trunk gh stands against a row of s that crosses the map.
        const string deco = "ssssssssss/ssssssssss/.gh......./........../..........";
        Edit("move", Tree(deco, top: ".........."), "--box 1,0,2,3 --to 6,2");
        Assert.Equal("ssssssssss/ssssssssss/........../........../......gh..", Rows(edited, "Deco"));
        Assert.Contains("  Deco 4 cells: goes on past the box", output);
        // Half of the trunk.
        Assert.Contains("cuts through something on Deco, which goes on here:\n    2: 2\n", Error("move", Tree(deco, top: ".........."), "--box 1,0,1,3 --to 6,2"));
    }

    [Fact]
    public void LeavesATileThatOnlyTheWallBesideTheThingHas()
    {
        // A wall s goes down at column 2 behind the trunk's h, with a corner tile t in the box. The other tree shows that t isn't the tree's.
        Edit("move", Map(("Ground", "kkkkkkkkkk/kkkkkkkkkk/kkkkkkkkkk/kkkkkkkkkk/kkkkkkkkkk/kkkkkkkkkk"), ("Deco", "..s......./..t......./.gh...gh../..s......./..s......./..s.......")), "--box 1,1,2,2 --to 5,4");
        Assert.Equal("..s......./..t......./......gh../..s......./..s......./..s..gh...", Rows(edited, "Deco"));
    }

    [Fact]
    public void LeavesALooseTileThatTwoCopiesOfTheThingDontHave()
    {
        // t touches only the thing, which stands against the wall s.
        Edit("move", Map(("Ground", "kkkkkkkkkkkk/kkkkkkkkkkkk/kkkkkkkkkkkk/kkkkkkkkkkkk/kkkkkkkkkkkk/kkkkkkkkkkkk"), ("Deco", "............/.t........../.gh.gh..gh../ssssssssssss/ssssssssssss/............")), "--box 1,1,2,2 --to 4,0");
        Assert.Equal("............/.t..gh....../....gh..gh../ssssssssssss/ssssssssssss/............", Rows(edited, "Deco"));
        Assert.Contains("  Deco 1 cells", output);
    }

    [Fact]
    public void RefusesABoxThatCutsThroughTheThing()
    {
        Assert.Contains("goes on to 1,0,2,2. Pass --box 1,0,2,3 for all of it", Error("move", Tree(), "--box 1,1,2,2 --to 6,2"));
        Assert.Contains("nothing stands out from the ground in 6,2,2,2", Error("copy", Tree(), "--box 6,2,2,2 --to 0,3"));
    }

    [Fact]
    public void TakesOnlyTheNamedLayers()
    {
        var map = Tree();
        Edit("move", map, "--box 1,0,2,3 --to 6,2 --layer Top");
        Assert.Equal("........../........../......ab../......de../..........", Rows(edited, "Top"));
        Assert.Equal(Rows(map, "Deco"), Rows(edited, "Deco"));
        Assert.Contains("objects 3: --layer names only layers", output);
        Assert.Contains("x=\"2.5\" y=\"0.5\"", Bytes(edited));
    }

    [Fact]
    public void TakesAThingOnTheGroundsLayerAndPutsTheGroundBack()
    {
        // t also is elsewhere without the thing, so it is ground.
        var map = Map(("Ground", "kkkkkkkkkk/kkabkkkkkk/kkdekkkktk/kkktkkkkkk/kkkkkkkkkk"), ("Top", "........../..gh....../..pq....../........../.........."));
        Edit("move", map, "--box 2,1,2,3 --to 6,0");
        Assert.Equal("kkkkkkabkk/kkkkkkdekk/kkkkkkkktk/kkktkkkkkk/kkkkkkkkkk", Rows(edited, "Ground"));
        Assert.Equal("......gh../......pq../........../........../..........", Rows(edited, "Top"));
    }

    [Fact]
    public void LeavesALayerWithParallax()
    {
        var map = Tree();
        File.WriteAllText(map, File.ReadAllText(map).Replace("name=\"Deco\"", "name=\"Deco\" parallaxx=\"0.5\""));
        Edit("move", map, "--box 1,0,2,3 --to 6,2");
        Assert.Equal(Rows(map, "Deco"), Rows(edited, "Deco"));
        Assert.Contains("cells: it moves at another speed than the map", output);
    }

    [Fact]
    public void ThingsOnABlockGoAlong()
    {
        // A platform with a ladder on another layer.
        var map = WithObjects(Map(("Back", "........../........../........../........../.........."), ("Art", "........../.abc....../.def....../.ghi....../.........."), ("Ladder", "........../..k......./..k......./..k......./.........."),
            ("Collision", "........../.JJJ....../........../........../..........")), "<object id=\"3\" x=\"4\" y=\"4\"><point/></object>");
        Edit("move", map, "--box 1,1,3,3 --to 6,1");
        Assert.Equal("........../......abc./......def./......ghi./..........", Rows(edited, "Art"));
        Assert.Equal("........../.......k../.......k../.......k../..........", Rows(edited, "Ladder"));
        Assert.Equal("........../......JJJ./........../........../..........", Rows(edited, "Collision"));
        Assert.Contains("id=\"3\" x=\"14\" y=\"4\"", Bytes(edited));
    }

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
    public void GroundThatIsSolidElsewhereGetsItsCollisionBack()
    {
        // The ledge k ends at a sign with one-way collision.
        var map = Map(("Ground", "kkkkkkkkkkkkk..../kkkkkkkkkkkkk..../................."), ("Deco", "............g..../............h..../................."), ("Collision", "XXXXXXXXXXXXJ..../XXXXXXXXXXXXX..../................."));
        Edit("move", map, "--box 12,0,1,2 --to 15,1 --layer Deco --layer Collision");
        Assert.Equal("XXXXXXXXXXXXX..../XXXXXXXXXXXXX..J./...............X.", Rows(edited, "Collision"));
    }

    [Fact]
    public void ALayerWithParallaxIsNotTheArtOfABlock()
    {
        var map = Map(("Art", "......./.abc.../.def.../.ghi.../......."), ("Far", "......./.kkk.../.kkk.../.kkk.../......."), ("Collision", "......./.XXX.../.XXX.../.XXX.../......."));
        File.WriteAllText(map, File.ReadAllText(map).Replace("name=\"Far\"", "name=\"Far\" parallaxx=\"0.5\""));
        Edit("block", map, "--like 1,1,3,3 --box 5,0,2,2");
        Assert.Contains("art from Art", output);
    }

    [Fact]
    public void FindsTheTilesetsOfAMapInAnotherFolder()
    {
        var folder = Directory.CreateDirectory(NewSmallPath(".dir")).FullName;
        var map = Tree();
        var older = Path.Combine(folder, "old.tmx");
        // As from "git show": the path to the tileset leads nowhere there.
        File.Copy(map, older);
        Edit("move", map, $"--box 1,0,2,3 --to 6,2 --under \"{older}\"");
        Assert.Equal(".ab......./.de......./......ab../......de../..........", Rows(edited, "Top"));
        var tsx = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(map), "source=\"([^\"]*)\"").Groups[1].Value;
        File.Copy(Path.Combine(Path.GetDirectoryName(map)!, tsx), Path.Combine(folder, tsx));
        Edit("move", map, $"--box 1,0,2,3 --to 6,2 --under \"{older}\"");
        File.AppendAllText(Path.Combine(folder, tsx), "<!-- changed -->");
        Assert.Contains("another file with other content", Error("move", map, $"--box 1,0,2,3 --to 6,2 --under \"{older}\""));
    }

    [Fact]
    public void InfoShowsOffsets()
    {
        var map = Tree();
        File.WriteAllText(map, File.ReadAllText(map).Replace("name=\"Deco\"", "name=\"Deco\" offsetx=\"3\" offsety=\"-2\""));
        Assert.Matches("Deco .*offsetx=3 offsety=-2", Cli.Run("info", map));
    }

    [Fact]
    public void TakesTheMiddleOfAShadowWhoseTileIsElsewhereInTheGroundToo()
    {
        var map = Map(("Ground", "kkkkkkkkkkkkk/kkqkkkkkkkkkk/kkkkkkkkkkkqk/kkkkkkkkkkkkk/kkkkkkkkkkkkk"), ("Deco", ".aaa........./.a.a........./.aaa........./............./............."));
        Edit("move", map, "--box 1,0,3,3 --to 6,2");
        Assert.Equal("kkkkkkkkkkkkk/kkkkkkkkkkkkk/kkkkkkkkkkkqk/kkkkkkkqkkkkk/kkkkkkkkkkkkk", Rows(edited, "Ground"));
    }

    [Fact]
    public void NamesGroundUnlikeTheRestAndTheCommandThatTakesIt()
    {
        // The q right under the trunk could be a shadow, but it is also somewhere else.
        Edit("copy", Map(("Ground", "kkkkkkkkkk/kkkkkkkkkk/kkqkkkkkqk/kkkkkkkkkk/kkkkkkkkkk"), ("Deco", ".ab......./.de......./........../........../..........")), "--box 1,0,3,3 --to 5,1");
        Assert.Contains("Ground 1 cells: unlike the ground around the box, but elsewhere in the map without this thing:\n    2: 2\nif some of that belongs to it: copy --layer Ground --box 2,2,1,1 --to 6,3", output);
    }

    [Fact]
    public void SaysByLayerWhyNothingStandsOutAndHowToTakeItAnyway()
    {
        // A fence s that goes on above and below the box, with collision.
        var error = Error("copy", Map(("Ground", "kkkkk/kkkkk/kkkkk/kkkkk/kkkkk/kkkkk/kkkkk/kkkkk/kkkkk"), ("Deco", ".s.../.s.../.s.../.s.../.s.../.s.../.s.../.s.../.s..."), ("Collision", ".X.../.X.../.X.../.X.../.X.../.X.../.X.../.X.../.X...")), "--box 0,4,3,1 --to 2,7");
        Assert.Contains("  Deco 1 cells: goes on past the box", error);
        Assert.Contains("  Ground 3 cells: ground, since the layer is filled all around the box", error);
        Assert.Contains("to take it anyway: copy --layer Deco --layer Collision --box 1,4,1,1 --to 3,7", error);
    }
}

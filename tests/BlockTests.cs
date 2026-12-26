using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>block, cut and move, on maps drawn with a letter per cell.</summary>
public class BlockTests : LetterMaps
{
    // A block with one-way collision on a background, and a layer that is only in part of the box.
    static string Platform() => Map(
        ("Back", "~~~~~~~~~/~~~~~~~~~/~~~~~~~~~/~~~~~~~~~/~~~~~~~~~/~~~~~~~~~"),
        ("Art", "........./.abc...../.def...../.ghi...../........./........."),
        ("Deco", "........./..k....../..k....../..k....../..k....../........."),
        ("Collision", "........./.JJJ...../........./........./........./........."));

    [Theory]
    [InlineData("5,1,3,3", "........./.abc.abc./.def.def./.ghi.ghi./........./.........", "........./.JJJ.JJJ./........./........./........./.........")]
    [InlineData("5,1,2,2", "........./.abc.ac../.def.gi../.ghi...../........./.........", "........./.JJJ.JJ../........./........./........./.........")]
    // Ground goes on past the map, so it has no edge there.
    [InlineData("5,1,4,5", "........./.abc.abbb/.def.deee/.ghi.deee/.....deee/.....deee", "........./.JJJ.JJJJ/........./........./........./.........")]
    public void PaintsABlockOfAnotherSizeLikeTheExample(string box, string art, string collision)
    {
        var map = Edit("block", Platform(), $"--like 1,1,3,3 --box {box}");
        Assert.Equal(art, Rows(map, "Art"));
        Assert.Equal(collision, Rows(map, "Collision"));
        Assert.Contains("block 1,1,3,3: art from Art, collision from Collision; not part of it: Back, Deco", output);
    }

    [Fact]
    public void LeavesOutTheCollisionOfALedgeBesideTheExample()
    {
        var map = Map(("Art", "........../.abc....../.def....../.def....../.ghi....../.........."), ("Coll", "........../.JJJ....../........../...JJJ..../........../.........."));
        Assert.Equal("........../.JJJ.JJJ../........../...JJJ..../........../..........", Rows(Edit("block", map, "--like 1,1,3,4 --box 5,1,3,4"), "Coll"));
        Assert.Contains("left out of 1,1,3,4, since it goes on from beside it and most of the block has none there: collision on Coll\n  3: 3", output);
    }

    [Fact]
    public void KeepsSparseTilesOfItsOwn()
    {
        // Decoration on a layer that was named, which goes on beside the block.
        var map = Map(("Art", "........../.abc....../.def....../.def....../.ghi....../.........."), ("Deco", "........../........../........../...kk...../........../.........."));
        Assert.Equal("........../........../........../...kk..k../........../..........", Rows(Edit("block", map, "--like 1,1,3,4 --box 5,1,3,4 --layer Art --layer Deco"), "Deco"));
        Assert.DoesNotContain("left out", output);
        // Collision that doesn't go on beside it.
        map = Map(("Art", "........../.abc....../.def....../.def....../.def....../.ghi....../.........."), ("Coll", "........../.JJJ....../........../........../..J......./........../.........."));
        Assert.Equal("........../.JJJ.JJJ../........../........../..J...J.../........../..........", Rows(Edit("block", map, "--like 1,1,3,5 --box 5,1,3,5"), "Coll"));
    }

    [Fact]
    public void AMoveToAnotherPlaceKeepsAllCollision()
    {
        // Two cells deep, with a ledge that goes on beside it.
        var map = Map(("Art", "............/.abbc......./.deef......./.deef......./.deef......./.deef......./.ghhi......./............"),
            ("Coll", "............/.XXXX......./.XXXX......./............/....JJ....../............/............/............"));
        Edit("move", map, "--box 1,1,4,6 --to 7,1");
        Assert.Equal("............/.......XXXX./.......XXXX./............/.....J....J./............/............/............", Rows(edited, "Coll"));
        Assert.DoesNotContain("left out", output);
    }

    [Fact]
    public void HasNoEdgeAtTheMapsBorderUnlessItIsKeptApart()
    {
        Assert.Equal(".....def./.abc.ghi./.def...../.ghi...../........./.........", Rows(Edit("block", Platform(), "--like 1,1,3,3 --box 5,0,3,2"), "Art"));
        Assert.Contains("no edge at the top, the border of the map", output);
        Assert.Equal(".....abc./.abc.ghi./.def...../.ghi...../........./.........", Rows(Edit("block", Platform(), "--like 1,1,3,3 --box 5,0,3,2 --no-join"), "Art"));
    }

    [Fact]
    public void ChangesOnlyTheRowsItPaints()
    {
        var map = Platform();
        var (before, after) = (Bytes(map).Split('\n'), Bytes(Edit("block", map, "--like 1,1,3,3 --box 5,2,3,3")).Split('\n'));
        // Three rows of art and one of collision.
        Assert.Equal(4, before.Zip(after).Count(p => p.First != p.Second));
        Assert.Equal(before.Length, after.Length);
    }

    [Fact]
    public void PillarsAndStripsNeedAnExampleThatHasThem()
    {
        Assert.Contains("cell 5,1, which has its edge at the left and right and top. Give one more --like <box>: a block that has such a cell, one cell wide", Error("block", Platform(), "--like 1,1,3,3 --box 5,1,1,3"));
        Assert.Contains("one cell high", Error("block", Platform(), "--like 1,1,3,3 --box 5,1,3,1"));
        Assert.Contains("at least three cells wide and high", Error("block", Map(("Art", "......./.ac..../.gi..../......./.......")), "--like 1,1,2,2 --box 4,1,3,2"));
        // A pillar as an example, which is open at its bottom.
        var pillar = Map(("Art", "p......../q......../q......../........./........."));
        Assert.Equal("p......../q..p...../q..q...../...q...../.........", Rows(Edit("block", pillar, "--like 0,0,1,3 --box 3,1,1,3"), "Art"));
        Assert.Contains("its bottom side has no edge although", Cli.Run("block", Map(("Art", "abc....../def....../def....../........./........."), ("Collision", "XXX....../XXX....../XXX....../........./.........")), edited, "--like", "0,0,3,3", "--box", "5,1,3,1"));
    }

    [Fact]
    public void GrowsTogetherWithTheSameTerrainOnItsLayer()
    {
        // Ground with a hill as the example, and a hill that stands in the ground.
        const string ground = "abc......../def......../def......../.........../bbbbbbbbbbb/eeeeeeeeeee";
        Assert.Equal("abc......../def......../def.abbc.../....deef.../bbbbeeeebbb/eeeeeeeeeee", Rows(Edit("block", Map(("Art", ground)), "--like 0,0,3,3 --box 4,2,4,3"), "Art"));
        Assert.Equal("abc......../def......../def.abbc.../....deef.../bbbbdeefbbb/eeeeeeeeeee", Rows(Edit("block", Map(("Art", ground)), "--like 0,0,3,3 --box 4,2,4,3 --no-join"), "Art"));
    }

    [Fact]
    public void JoinsAWallThroughASecondExampleAndKeepsItsCollision()
    {
        // The platform has no tile for a wall with a platform at its side, but the hill has.
        var map = Map(("Art", "ac.abc...d/gi.def...d/...def...d/.........d/.........d"), ("Collision", "JJ.JJJ...X/.........X/.........X/.........X/.........X"));
        Edit("block", map, "--like 0,0,2,2 --like 3,0,3,3 --box 6,3,3,1 --open bottom");
        Assert.Equal("ac.abc...d/gi.def...d/...def...d/......abbe/.........d", Rows(edited, "Art"));
        Assert.Equal("JJ.JJJ...X/.........X/.........X/......JJJX/.........X", Rows(edited, "Collision"));
    }

    [Fact]
    public void SaysWhenAnEdgeIsAgainstOtherTiles()
    {
        var map = Map(("Art", "abc...k/def...k/ghi...k/......k"));
        Assert.Equal("abc...k/def.ack/ghi.gik/......k", Rows(Edit("block", map, "--like 0,0,3,3 --box 4,1,2,2 --no-join"), "Art"));
        Assert.Contains("its right side has an edge against other tiles; --open right", output);
        Edit("block", map, "--like 0,0,3,3 --box 4,1,2,2 --open right --no-join");
        Assert.Equal("abc...k/def.abk/ghi.ghk/......k", Rows(edited, "Art"));
        Assert.DoesNotContain("against other tiles", output);
        Assert.Contains("--open takes left", Error("block", map, "--like 0,0,3,3 --box 4,1,2,2 --open east"));
    }

    [Fact]
    public void PaintsOnAnotherLayerAndLikeABlockInAnotherMap()
    {
        var map = Map(("Art", "......./......./......./......."), ("Front", "......./......./......./......."), ("Collision", "......./......./......./......."));
        Edit("block", map, $"--from \"{Platform()}\" --like 1,1,3,3 --to-layer Front --box 1,1,2,2");
        Assert.Equal("......./......./......./.......", Rows(edited, "Art"));
        Assert.Equal("......./.ac..../.gi..../.......", Rows(edited, "Front"));
        Assert.Equal("......./.JJ..../......./.......", Rows(edited, "Collision"));
    }

    [Fact]
    public void RefusesABoxThatIsNotABlock()
    {
        Assert.Contains("no layer has a block that fills 0,1,3,3", Error("block", Platform(), "--like 0,1,3,3 --box 5,1,3,3"));
        Assert.Contains("--like is required", Error("block", Platform(), "--box 5,1,3,3"));
    }

    [Fact]
    public void CutsAPitThroughTwoKindsOfTerrain()
    {
        // The strip at the bottom, qqq, has an example with edges: p at the left and k at the right.
        const string art = "abc...pqk/def....../def....../bbbbbbbbb/eeeeeeeee/qqqqqqqqq";
        const string collision = "XXX...JJJ/XXX....../XXX....../XXXXXXXXX/XXXXXXXXX/XXXXXXXXX";
        var map = Map(("Art", art), ("Collision", collision));
        Edit("cut", map, "--like 0,0,3,3 --like 6,0,3,1 --box 4,3,2,3");
        Assert.Equal("abc...pqk/def....../def....../bbbc..abb/eeef..dee/qqqk..pqq", Rows(edited, "Art"));
        // The strip's example is one-way, but the ground beside the pit stays solid.
        Assert.Equal("XXX...JJJ/XXX....../XXX....../XXXX..XXX/XXXX..XXX/XXXX..XXX", Rows(edited, "Collision"));
        Edit("cut", map, "--like 0,0,3,3 --box 4,3,2,3");
        Assert.EndsWith($"Art: left as they are, since no example has their tile with that edge (add a --like block that has it, or set them):\n  {Land}:10\n    5: 3,6", output);
    }

    [Fact]
    public void CutsTerrainOnAnotherLayerThanTheExamples()
    {
        // The hill in front is the example, but the pit goes through the ground behind it. The background stays, although it has the same tiles.
        var map = Map(("Back", "eeeeeeeeee/eeeeeeeeee/eeeeeeeeee/eeeeeeeeee"), ("Ground", "........../........../bbbbbbbbbb/eeeeeeeeee"),
            ("Front", ".abc....../.def....../.def....../.........."), ("Collision", ".XXX....../.XXX....../XXXXXXXXXX/XXXXXXXXXX"));
        Edit("cut", map, "--like 1,0,3,3 --box 6,2,2,2");
        Assert.Equal("........../........../bbbbbc..ab/eeeeef..de", Rows(edited, "Ground"));
        Assert.Equal(".XXX....../.XXX....../XXXXXX..XX/XXXXXX..XX", Rows(edited, "Collision"));
        Assert.Equal(Rows(map, "Back"), Rows(edited, "Back"));
        Assert.Equal(Rows(map, "Front"), Rows(edited, "Front"));
    }

    [Fact]
    public void CuttingOneLayerKeepsTheCollisionOfTheOther()
    {
        Edit("cut", Map(Hill), "--like 1,1,3,3 --box 1,1,3,3 --to-layer Front");
        Assert.Equal("........../........../........../........../..........", Rows(edited, "Front"));
        Assert.Equal("........../........../........../XXXXXXXXXX/XXXXXXXXXX", Rows(edited, "Collision"));
        Assert.Contains("collision stays where other layers still have terrain; without --to-layer it is cut too:\n    3: 1-3", output);
    }

    [Fact]
    public void ASecondCutFinishesTheEdges()
    {
        // The pit is there already, but the ground beside it has no edges.
        var map = Map(("Art", "abc...pqk/def....../def....../bbbb..bbb/qqqq..qqq"), ("Collision", "XXX....../XXX....../XXX....../XXXX..XXX/XXXX..XXX"));
        Edit("cut", map, "--like 0,0,3,3 --box 4,3,2,2");
        Assert.Equal("abc...pqk/def....../def....../bbbc..abb/qqqq..qqq", Rows(edited, "Art"));
        Assert.Contains($"Art: left as they are, since no example has their tile with that edge (add a --like block that has it, or set them):\n  {Land}:10\n    4: 3,6", output);
        Edit("cut", edited, "--like 0,0,3,3 --like 6,0,3,1 --box 4,3,2,2");
        Assert.Equal("abc...pqk/def....../def....../bbbc..abb/qqqk..pqq", Rows(edited, "Art"));
    }

    [Fact]
    public void RefusesACutWithoutTerrain() =>
        Assert.Contains("no layer has terrain in or beside 6,0,2,1. Pass --to-layer <name>, the layer to cut. Layers with tiles in the box: none", Error("cut", Map(Hill), "--like 1,1,3,3 --box 6,0,2,1"));

    [Fact]
    public void CheckListsWhereArtAndCollisionDisagree()
    {
        // A one-way platform of the ground's inside tile e, an invisible wall at the right, and k as decoration.
        const string art = "k.abc...../..eee...../bbbbbbbbbb/eeeeeeeeee", back = "~~~~~~~~~~/~~~~~~~~~~/~~~~~~~~~~/~~~~~~~~~~";
        const string solid = "..JJJ....X/.........X/XXXXXXXXXX/XXXXXXXXXX";
        string Check(string collision) => Cli.Run("check", Map(("Back", back), ("Art", art), ("Collision", collision)));
        Assert.StartsWith("collision without terrain: 2 cells\n  0: 9\n  1: 9\nhighest step up: none\nwidest gap: none\n  read as ground: SolidCollision; one-way: JumpThroughCollision\ncollision rule: ", Check(solid));
        Assert.StartsWith($"terrain without collision: 2 cells\n Art {Land}:4 x2\n  3: 6-7\nhighest step up: none\nwidest gap: none\n  read as ground: SolidCollision; one-way: JumpThroughCollision\ncollision rule: ", Check("..JJJ...../........../XXXXXXXXXX/XXXXXX..XX"));
        Assert.StartsWith("art and collision agree\n", Check(solid.Replace(".X/", "../")));
    }

    // A solid hill on its own layer that stands in the ground.
    static readonly (string, string)[] Hill =
    [
        ("Ground", "........../........../........../kkkkkkkkkk/qqqqqqqqqq"), ("Front", "........../.abc....../.def....../.def....../.........."), ("Collision", "........../.XXX....../.XXX....../XXXXXXXXXX/XXXXXXXXXX"),
    ];

    [Fact]
    public void MovesAndResizesABlockAndPutsBackTheCollisionUnderIt()
    {
        Edit("move", Map(Hill), "--box 1,1,3,3 --to 5,1,4,3");
        Assert.Equal("........../.....abbc./.....deef./.....deef./..........", Rows(edited, "Front"));
        Assert.Equal("........../.....XXXX./.....XXXX./XXXXXXXXXX/XXXXXXXXXX", Rows(edited, "Collision"));
        Assert.Contains($"Collision: put back under it what the same art has elsewhere: {Land}:13\n    3: 1-3", output);
        Assert.DoesNotContain("can't tell", output);
        // Overlapping its old place, without a size.
        Assert.Equal("........../..abc...../..def...../..def...../..........", Rows(Edit("move", Map(Hill), "--box 1,1,3,3 --to 2,1"), "Front"));
        Assert.Equal("........../..XXX...../..XXX...../XXXXXXXXXX/XXXXXXXXXX", Rows(edited, "Collision"));
    }

    [Fact]
    public void SaysWhatItCantKnowUnderAMovedBlock()
    {
        // The same ground is solid on one side of the hill and not on the other.
        var map = Map(Hill[0], Hill[1], ("Collision", "........../.XXX....../.XXX....../XXXX....../XXXXXXXXXX"));
        Edit("move", map, "--box 1,1,3,3 --to 6,1,3,3");
        Assert.Equal("........../......XXX./......XXX./X.....XXX./XXXXXXXXXX", Rows(edited, "Collision"));
        Assert.Contains("Collision: can't tell what belongs under it here, so these are empty; check them:\n    3: 1-3", output);
        Assert.Contains("Front: the cells it left are empty. A map doesn't record", output);
    }

    [Fact]
    public void PutsBackTheCollisionOfArtThatIsOnlyElsewhere()
    {
        // Nothing in row 3 shows what the ground under the hill has, but row 4 does.
        var map = Map(("Ground", "........../........../........../.kkk....../kkkkkkkkkk"), Hill[1], ("Collision", "........../.XXX....../.XXX....../.XXX....../XXXXXXXXXX"));
        Edit("move", map, "--box 1,1,3,3 --to 6,0,3,3");
        Assert.Equal("......XXX./......XXX./......XXX./.XXX....../XXXXXXXXXX", Rows(edited, "Collision"));
        Assert.DoesNotContain("can't tell", output);
    }

    [Fact]
    public void PutsBackWhatAnOlderMapHas()
    {
        var older = Map(Hill[0], ("Front", "........../..k......./........../........../.........."), ("Collision", "........../........../........../XXJJXXXXXX/XXXXXXXXXX"));
        Edit("move", Map(Hill), $"--box 1,1,3,3 --to 6,1,3,3 --under \"{older}\"");
        Assert.Equal("........../..k...abc./......def./......def./..........", Rows(edited, "Front"));
        Assert.Equal("........../......XXX./......XXX./XXJJXXXXXX/XXXXXXXXXX", Rows(edited, "Collision"));
        Assert.DoesNotContain("the cells it left", output);
        Assert.Contains("but the map is 10x5", Error("move", Map(Hill), $"--box 1,1,3,3 --to 6,1 --under \"{Platform()}\""));
    }

    [Fact]
    public void WorksInABatchAndSaysWhichObjectsStay()
    {
        var map = Map(Hill);
        File.WriteAllText(map, File.ReadAllText(map).Replace("</map>", " <objectgroup id=\"7\" name=\"O\"><object id=\"3\" x=\"4\" y=\"2\"><point/></object><object id=\"4\" x=\"16\" y=\"2\"><point/></object></objectgroup>\n</map>"));
        var lines = NewSmallPath(".txt");
        File.WriteAllText(lines, "block --like 1,1,3,3 --box 6,1,3,3\nmove --box 1,1,3,3 --to 2,1,2,2\ncut --like 6,1,3,3 --box 6,1,1,3");
        Assert.Contains("also in the box, but not moved because the size changes: objects 3\n", Cli.Run("batch", map, edited, "--file", lines));
        Assert.Equal("........../..ac...ac./..df...df./.......df./..........", Rows(edited, "Front"));
    }
}

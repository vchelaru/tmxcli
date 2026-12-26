using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>paint, on maps drawn with a letter per cell.</summary>
public class PaintTests : LetterMaps
{
    // abc/def/ghi are the corners, sides and inside, s t u v the inner corners top left, top right, bottom left and bottom right.
    // Slopes: w up and x down in one cell, y and z up and 0 and 1 down over two cells, 3 and 4 up over two rows. 2 goes below y and z.
    // 6 is solid collision in the shape of x, and k the ground around it from above.
    static string Tileset(params string[] more)
    {
        var file = Write("""<tileset name="x" tilewidth="2" tileheight="2" tilecount="32" columns="2"><image source="art.png" width="4" height="64"/></tileset>""", ".tsx");
        Run("tile", $"--id {Id('X')} --id {Id('6')} --type SolidCollision");
        Run("tile", $"--id {Id('J')} --type JumpThroughCollision");
        foreach (var (tile, polygon) in new[] { ('w', "0,2 2,0 2,2"), ('x', "0,0 2,2 0,2"), ('6', "0,0 2,2 0,2"), ('y', "0,2 2,1 2,2"), ('z', "0,1 2,0 2,2 0,2"), ('0', "0,0 2,1 2,2 0,2"), ('1', "0,1 2,2 0,2"), ('3', "0,2 1,0 2,0 2,2"), ('4', "1,2 2,0 2,2") })
            Run("tile", $"--id {Id(tile)} --polygon \"{polygon}\"");
        string[] roles = ["top-left", "top", "top-right", "left", "fill", "right", "bottom-left", "bottom", "bottom-right"];
        string[] inner = ["inner-top-left", "inner-top-right", "inner-bottom-left", "inner-bottom-right"];
        Run("terrain", "--name Dirt " + string.Join(" ", roles.Select((r, i) => $"--role {i}={r}").Concat(inner.Select((r, i) => $"--role {Id('s') + i}={r}"))
            .Append($"--role {string.Join(",", "wxyz0134".Select(Id))}=slope --role {Id('2')}=under:{Id('y')},{Id('z')}")));
        foreach (var command in more) Run(command.Split(' ')[0], command[command.IndexOf(' ')..]);
        return Path.GetFileNameWithoutExtension(file);

        void Run(string command, string options) => Cli.Run([command, file, file, .. Text.SplitWords(options)]);
    }

    static int Id(char letter) => Letters.IndexOf(letter) - 1;

    static readonly string Set = Tileset();

    static string Empty(int width, int height, char fill = '.') => string.Join("/", Enumerable.Repeat(new string(fill, width), height));

    string Paint(string map, string options) => Rows(Edit("paint", map, options), "Art");

    [Fact]
    public void PaintsAFreeShapeWithItsCornersFromAbove()
    {
        var map = MapWith(Set, ("Art", Empty(8, 7, 'k')), ("Deco", Empty(8, 7, '~')));
        Assert.Equal("kkkkkkkk/kkabbckk/kaseetck/kdeeeefk/kgueevik/kkghhikk/kkkkkkkk", Paint(map, "--terrain Dirt --to-layer Art --at 1,1 --draw .####.|######|######|######|.####."));
        Assert.Contains("replaced 26 cells of other tiles", output);
        // Rows drawn on lines of their own are the same, and so is a shape made of boxes.
        var rows = Rows(edited, "Art");
        Assert.Equal(rows, Paint(map, "--terrain Dirt --to-layer Art --at 1,1 --draw \"\n.####.\n######\n######\n######\n.####.\n\""));
        Assert.Equal(rows, Paint(map, "--terrain Dirt --to-layer Art --box 2,1,4,5 --box 1,2,6,3"));
    }

    [Fact]
    public void JoinsTheSameTerrainAndKeepsAllOtherCells()
    {
        var map = MapWith(Set, ("Art", "abbc..../deef..k./ghhi..../......../......../kk......"), ("Deco", Empty(8, 6, '~')));
        Assert.Equal("abbc..../deetbck./ghueef../..deef../..ghhi../kk......", Paint(map, "--terrain Dirt --at 1,1 --draw ...##|.####|.####|.####"));
        var (before, after) = (Bytes(map).Split('\n'), Bytes(edited).Split('\n'));
        Assert.Equal(before.Length, after.Length);
        Assert.Equal(4, before.Zip(after).Count(p => p.First != p.Second));
        // The same again changes nothing at all.
        var once = Bytes(edited);
        Cli.Run("paint", edited, edited, "--terrain", "Dirt", "--at", "1,1", "--draw", "...##|.####|.####|.####");
        Assert.Equal(once, Bytes(edited));
    }

    [Fact]
    public void ErasesAndGivesTheRestEdges()
    {
        const string pond = "kkkkkkkk/kabbbbck/kdeeeefk/kdeeeefk/kghhhhik/kkkk~kkk";
        Assert.Equal("kkkkkkkk/kabbckkk/kdeetbck/kdeeeefk/kghhhhik/kkkk~kkk", Paint(MapWith(Set, ("Art", pond)), "--terrain Dirt --erase 5,1,2,1"));
        Assert.Contains($"the erased cells got {Set}:{Id('k')}, the most common tile around", output);
        // On a layer with gaps they become empty, and the collision goes too. What isn't the terrain's stays.
        var map = MapWith(Set, ("Art", ".../bbb/eee/eee"), ("Coll", ".J./XXX/XXX/XXX"));
        Assert.Equal(".../c.a/f.d/tbs", Paint(map, "--terrain Dirt --at 1,0 --draw -|-|-"));
        Assert.Equal(".J./X.X/X.X/XXX", Rows(edited, "Coll"));
        Assert.DoesNotContain("the erased cells got", output);
    }

    [Fact]
    public void RepairsATileBesideTheShapeThatWasWrongBefore()
    {
        // The ground below the old hill still has its top edge, b. The part below the painted cells gets the inside, and the rest stays.
        var map = MapWith(Set, ("Art", "......../...abc../...def../bbbbbbbb/eeeeeeee"));
        Assert.Equal("......../.abbbc../.deeef../bseeebbb/eeeeeeee", Paint(map, "--terrain Dirt --box 1,1,4,2"));
    }

    const string Floor = "........./........./........./bbbbbbbbb/eeeeeeeee";

    [Theory]
    // One cell, two cells, and up and down.
    [InlineData("1,2", "./#\\", "........./........./..wbx..../bbeeebbbb/eeeeeeeee")]
    [InlineData("1,2", "//#\\\\", "........./........./.yzb01.../b22eeebbb/eeeeeeeee")]
    // On from row to row, with a cell that has its own tile below the slope.
    [InlineData("1,1", "..//\\\\|//####\\\\", "........./...yz01../.yz22ee01/b22eeeeee/eeeeeeeee")]
    [InlineData("1,1", "..//\\.|//####", "........./...yzx.../.yz22ec../b22eeetbb/eeeeeeeee")]
    // Two rows high in one cell.
    [InlineData("1,1", "./#\\|./##", "........./..4bx..../..3ef..../bbeetbbbb/eeeeeeeee")]
    public void PicksTheSlopesThatFitTheDrawing(string at, string draw, string rows)
    {
        Assert.Equal(rows, Paint(MapWith(Set, ("Art", Floor)), $"--terrain Dirt --at {at} --draw {draw}"));
        Assert.DoesNotContain("slopes", output);
    }

    [Theory]
    [InlineData("--at 1,2 --draw ///#", "no slope tiles that go up to the right over the 3 / at 1,2, 3 wide and 1 high. It has them 1 wide and 1 high, 1 wide and 2 high, 2 wide and 1 high; draw one of those")]
    [InlineData("--at 1,1 --draw .\\|.\\|.#", "no slope tiles that go down to the right over the 2 \\ at 2,1, 1 wide and 2 high")]
    [InlineData("--at 1,2 --draw /.", "these slopes need terrain to the right, since they are solid there; draw # or another slope next to them:\n    2: 1")]
    [InlineData("--at 1,1 --draw /#", "these slopes need terrain below, since they are solid there; draw # or another slope next to them:\n    1: 1")]
    [InlineData("--box 4,1,1,1", "terrain Dirt has no tile for these cells:\n  top-bottom-left-right\n    1: 4\nGive a tile of ")]
    [InlineData("--at 1,2 --draw #a", "--draw row 1 has a; it takes # for terrain")]
    [InlineData("--at 8,2 --draw ##", "the # in row 1, column 2 is at 9,2, outside the 9x5 map")]
    [InlineData("--draw ##", "--draw and --at x,y go together")]
    [InlineData("--erase 9,0,1,1", "outside the 9x5 map")]
    [InlineData("", "give the shape")]
    [InlineData("--box 1,1,2,2 --layer Art", "--to-layer")]
    public void RefusesWhatItCantPaint(string options, string message) => Assert.Contains(message, Error("paint", MapWith(Set, ("Art", Floor)), $"--terrain Dirt {options}"));

    [Fact]
    public void NamesTheTerrainsThereAre()
    {
        var map = MapWith(Set, ("Art", Floor));
        Assert.Contains("no tileset has a terrain named Sand. Terrains: Dirt. Store one with", Error("paint", map, "--terrain Sand --box 1,1,2,2"));
        Assert.Contains("pass --to-layer <name>. Layers: Art", Error("paint", MapWith(Set, ("Art", Empty(5, 5))), "--terrain Dirt --box 1,1,2,2"));
        // Two tilesets with a terrain of that name.
        Cli.Run("map-tileset", map, map, "--add", Path.Combine(Path.GetDirectoryName(map)!, Tileset() + ".tsx"));
        Assert.Contains($"pass --terrain \"{Set}:Dirt\" or ", Error("paint", map, "--terrain Dirt --box 1,1,2,2"));
        Assert.Equal("........./.ac....../.df....../bstbbbbbb/eeeeeeeee", Paint(map, $"--terrain {Set}:Dirt --box 1,1,2,2"));
    }

    [Fact]
    public void SaysWhatASlopeLostAndWhatIsAboveOne()
    {
        var map = MapWith(Set, ("Art", "......../......../..wbx.../bbeeebbb/eeeeeeee"));
        Paint(map, "--terrain Dirt --erase 3,2,1,1");
        Assert.Contains("lost the terrain they lead to or stand on; draw them again or erase them:\n    2: 2,4", output);
        Assert.Equal("......../......../......../bbbbbbbb/eeeeeeee", Paint(map, "--terrain Dirt --erase 2,2,3,1"));
        Assert.DoesNotContain("lost", output);
        Paint(MapWith(Set, ("Art", "......../..abbc../..deef../..deef../bbeeeebb/eeeeeeee")), "--terrain Dirt --at 2,3 --draw /");
        Assert.Contains("there is terrain right above these slopes; draw - there to clear it:\n    3: 2", output);
    }

    [Fact]
    public void BringsTheCollisionThatTheTerrainHasInTheMap()
    {
        // Solid ground, and a platform of the same art that is one-way.
        var map = MapWith(Set, ("Art", "........../......abc./......def./bbbbbbeeeb/eeeeeeeeee"), ("Coll", "........../......JJJ./........../XXXXXXXXXX/XXXXXXXXXX"));
        Assert.Equal("........../......abc./..wbbbsef./bbeeeeeeeb/eeeeeeeeee", Paint(map, "--terrain Dirt --at 2,2 --draw /###"));
        Assert.Contains("it gets SolidCollision on Coll, its most common; elsewhere it has JumpThroughCollision", output);
        Assert.Contains("the same terrain with other collision is beside it here. The art joins", output);
        Assert.Contains("--to-layer:\n    2: 6", output);
        // The slope gets the collision tile of its shape, which the tileset has only for the other direction.
        Assert.StartsWith($"{Set}:{Id('6')}/H ", Cli.Run("tiles", edited, "--layer", "Coll", "--at", "2,2"));
        Assert.StartsWith($"{Set}:{Id('X')} ", Cli.Run("tiles", edited, "--layer", "Coll", "--at", "3,2"));
        // Like the platform instead: one-way at the top, and nothing below.
        Assert.Equal("........../.abc..abc./.def..def./beeebbeeeb/eeeeeeeeee", Paint(map, "--like 6,1,3,2 --like 0,2,6,3 --box 1,1,3,2"));
        Assert.Equal("........../.JJJ..JJJ./........../XXXXXXXXXX/XXXXXXXXXX", Rows(edited, "Coll"));
        // Erasing the platform takes its own kind along.
        Paint(map, "--terrain Dirt --erase 6,1,3,2");
        Assert.Equal("........../........../........../XXXXXXXXXX/XXXXXXXXXX", Rows(edited, "Coll"));
    }

    [Fact]
    public void RefusesASlopeWithoutCollisionOfItsShape()
    {
        var map = MapWith(Set, ("Art", Floor), ("Coll", "........./........./........./XXXXXXXXX/XXXXXXXXX"));
        Assert.Contains("Coll has the collision of terrain Dirt, but no tile of type SolidCollision has the shape of slope " + $"{Set}:{Id('y')}, \"0,2 2,1 2,2\"", Error("paint", map, "--terrain Dirt --at 1,2 --draw //#"));
        // One whose own tile collides needs none.
        var own = Tileset($"tile --id {Id('y')} --id {Id('z')} --type SolidCollision");
        Edit("paint", MapWith(own, ("Art", Floor), ("Coll", "........./........./........./XXXXXXXXX/XXXXXXXXX")), "--terrain Dirt --at 1,2 --draw //#");
        Assert.Equal("........./........./...X...../XXXXXXXXX/XXXXXXXXX", Rows(edited, "Coll"));
    }

    [Fact]
    public void PaintsInFrontAndLearnsTheCollisionElsewhere()
    {
        var map = MapWith(Set, ("Art", Floor), ("Front", Empty(9, 5)), ("Coll", "........./........./........./XXXXXXXXX/XXXXXXXXX"));
        Edit("paint", map, "--terrain Dirt --to-layer Front --box 3,1,3,4");
        Assert.Equal(Floor, Rows(edited, "Art"));
        Assert.Equal("........./...abc.../...def.../...def.../...def...", Rows(edited, "Front"));
        Assert.Equal("........./...XXX.../...XXX.../XXXXXXXXX/XXXXXXXXX", Rows(edited, "Coll"));
        // A map without any of it says so, unless another map shows it.
        var empty = MapWith(Set, ("Art", Empty(5, 5)), ("Coll", Empty(5, 5)));
        Paint(empty, "--terrain Dirt --to-layer Art --box 1,1,3,3");
        Assert.Contains("nothing shows which collision goes with it", output);
        Assert.Equal("...../.abc./.def./.ghi./.....", Paint(empty, $"--terrain Dirt --from \"{map}\" --box 1,1,3,3"));
        Assert.Equal("...../.XXX./.XXX./.XXX./.....", Rows(edited, "Coll"));
    }

    [Fact]
    public void LearnsTilesAndSlopesFromAnExample()
    {
        // Land has no stored roles. Its slopes are known by the collision over them: 6 is a slope down here.
        var map = MapWith(Tileset("terrain --name Dirt --remove 0 --remove 1"), ("Art", "............./.......abx.../bbbbbbbeeqbbb/eeeeeeeeeeeee"), ("Coll", "............./.......XX6.../XXXXXXXXXXXXX/XXXXXXXXXXXXX"));
        // The end of the slope has a tile of its own below it, q.
        Assert.Equal("............./.abx...abx.../beeqbbbeeqbbb/eeeeeeeeeeeee", Paint(map, "--like 0,0,13,4 --at 1,1 --draw ##\\"));
        Assert.Equal("............./.XX6...XX6.../XXXXXXXXXXXXX/XXXXXXXXXXXXX", Rows(edited, "Coll"));
        Assert.Contains("\n  top-bottom\n    2: 2\n", Error("paint", map, "--like 0,0,13,4 --erase 2,3,1,1"));
        Assert.Contains("Add a --like box around terrain that has", Error("paint", map, "--like 0,0,13,4 --box 1,1,1,1"));
        Assert.Contains("It has none that go up to the right at all", Error("paint", map, "--like 0,0,13,4 --at 1,1 --draw /#"));
        // From above, on ground that fills the layer.
        const string pond = "kkkkkkkkkk/kkabckkkkk/kasetckkkk/kdeeefkkkk/kguevikkkk/kkghikkkkk/kkkkkkkkkk";
        Assert.Equal("kkkkkkkkkk/kkabckkack/kasetckdfk/kdeeefkdfk/kguevikgik/kkghikkkkk/kkkkkkkkkk", Paint(Map(("Art", pond)), "--like 0,0,7,7 --box 7,1,2,4"));
        Assert.Contains("no layer has terrain there that ends", Error("paint", Map(("Art", pond)), "--like 7,1,2,2 --box 1,1,3,3"));
    }

    [Fact]
    public void UsesTheExamplesTilesWhereTheirSurroundingsAreAlike()
    {
        // The inside has a tile of its own at the bottom.
        var map = Map(("Art", "............../.abc........../.def........../.dqf.........."));
        Assert.Equal("............../.abc.abbbbbbc./.def.deeeeeef./.dqf.dqqqqqqf.", Paint(map, "--like 1,1,3,3 --box 5,1,8,3"));
        // This hill has no bottom edge, since it stands on something else.
        map = Map(("Art", "........./........./.abc...../.def...../kkkkkkkkk"));
        Assert.Equal("........./........./.abc.abc./.def.def./kkkkkkkkk", Paint(map, "--like 1,2,3,2 --box 5,2,3,2"));
        Assert.DoesNotContain("only against other tiles", output);
        Paint(map, "--like 1,2,3,2 --box 5,1,3,2");
        Assert.Contains("the example shows these edges only against other tiles, so they may not look like an edge here", output);
        Assert.Contains("\n    2: 5-7", output);
    }

    [Fact]
    public void LeavesALadderOutOfTheCollision()
    {
        var map = Map(("Art", "......../.ac...../.df...../.df....."), ("Coll", "......../.JJ...../......../........"), ("Coll2", "......../.L....../.L....../.L......"));
        Paint(map, "--like 1,1,2,3 --box 5,1,2,3");
        Assert.Equal("......../.JJ..JJ./......../........", Rows(edited, "Coll"));
        Assert.Equal(Rows(map, "Coll2"), Rows(edited, "Coll2"));
    }

    [Fact]
    public void PicksByProbabilityAndTheSameEachTime()
    {
        var set = Tileset($"terrain --name Dirt --role {Id('5')}=fill --role {Id('7')}=fill", $"tile --id {Id('5')} --probability 0.25", $"tile --id {Id('7')} --probability 0");
        var map = MapWith(set, ("Art", Empty(40, 40)));
        var rows = Paint(map, "--terrain Dirt --to-layer Art --box 0,0,40,40");
        Assert.InRange(rows.Count(c => c == '5'), 220, 420);
        Assert.DoesNotContain('7', rows);
        Assert.Equal(rows, Paint(map, "--terrain Dirt --to-layer Art --box 0,0,40,40"));
        // What is there and fits stays, whichever it is.
        Assert.StartsWith("757", Paint(MapWith(set, ("Art", "757e/eeee")), "--terrain Dirt --box 0,0,4,2"));
    }

    [Fact]
    public void TerrainWithoutInnerCornersGetsThePlainTileAndSaysSo()
    {
        var map = MapWith(Tileset(string.Join(" ", "stuv".Select(c => $"--remove {Id(c)}").Prepend("terrain --name Dirt"))), ("Art", Floor));
        Assert.Equal("........./........./...abc.../bbbeeebbb/eeeeeeeee", Paint(map, "--terrain Dirt --box 3,2,3,1"));
        Assert.Contains("it has no tiles for inner corners, so these got the tile without one:\n    3: 3,5", output);
        // With some of them, the missing one is refused.
        Assert.Contains("  inner-top-left\n    2: 3\n    3: 2\n", Error("paint", MapWith(Tileset($"terrain --name Dirt --remove {Id('s')}"), ("Art", Floor)), "--terrain Dirt --at 2,1 --draw .###|####"));
    }

    [Fact]
    public void NamesTilesBesideItThatMayBelongToIt()
    {
        // The strip is one cell high on k, which may be the same terrain without a role.
        var map = MapWith(Set, ("Art", "........./........./........./kkkkkkkkk/kkkkkkkkk"));
        Assert.Contains($"If {Set}:{Id('k')} beside them is the same terrain, give them roles too", Error("paint", map, "--terrain Dirt --to-layer Art --box 2,2,3,1"));
    }

    [Fact]
    public void WorksInABatchWithRowsSeparatedByBars()
    {
        var lines = Write("paint --terrain Dirt --at 1,2 --draw './#\\'\npaint --terrain Dirt --at 5,2 --draw '/#\\'\n", ".txt");
        Cli.Run("batch", MapWith(Set, ("Art", Floor)), edited, "--file", lines);
        Assert.Equal("........./........./..wbxwbx./bbeeeeeeb/eeeeeeeee", Rows(edited, "Art"));
    }

    [Fact]
    public void WaterInTheExampleGivesNoTilesToSolidGround()
    {
        // The water p, with a type of its own, is in the middle of the ground's top.
        var map = Map(
            ("Art", "............................/.abbppbbc.................../.deeeeeef.................../.ghhhhhhi.................../............................/............................/............................/............................"),
            ("Collision", "............................/.XXXLLXXX.................../.XXXLLXXX.................../.XXXLLXXX.................../............................/............................/............................/............................"));
        Assert.EndsWith("/..abbbbbbbbbbbbbbbbbbbbbc.../..ghhhhhhhhhhhhhhhhhhhhhi.../............................", Paint(map, "--like 0,0,10,5 --box 2,5,23,2"));
        Assert.DoesNotContain("L", Rows(edited, "Collision").Split('/')[5]);
    }
}

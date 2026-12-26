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
        Assert.Contains("pass --to-layer <name>. Layers: Art, Deco", Error("paint", MapWith(Set, ("Art", Empty(5, 5)), ("Deco", Empty(5, 5))), "--terrain Dirt --box 1,1,2,2"));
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

    // A hill abc/def of stacked blocks, whose sides are only in front of it, with the water q and p in it, on the floor 7.
    static string Stacked() => Map(
        ("Art", "......................../......................../......................../......................../......................../.....abqqqqbc.........../.....abppppbbbbbbbbbbbbb/..abbeeppppeeeeeeeeeeeee/777777777777777777777777"),
        ("Front", "......................../......................../......................../......................../......................../.....abc..abc.........../.....def..def.........../.....def..def.........../........................"),
        ("Coll", "......................../......................../......................../......................../......................../.....XXXLLXXX.........../.....XXXLLXXXXXXXXXXXXXX/..XXXXXXLLXXXXXXXXXXXXXX/XXXXXXXXXXXXXXXXXXXXXXXX"));

    [Fact]
    public void AnExampleWithTheFloorStackedBlocksAndHiddenTilesGivesNoWrongTile()
    {
        var map = Stacked();
        // No edge, water or floor is inside the new hill. The top of the one below it goes away.
        Assert.Equal("......................../......................../................ac....../...............aeec...../...............deeec..../.....abqqqqbc..deeef..../.....abppppbbbbeeeeebbbb/..abbeeppppeeeeeeeeeeeee/777777777777777777777777",
            Paint(map, "--like 1,4,23,5 --at 15,2 --draw .##..|####.|#####|#####"));
        Assert.Equal("......................../......................../................XX....../...............XXXX...../...............XXXXX..../.....XXXLLXXX..XXXXX..../.....XXXLLXXXXXXXXXXXXXX/..XXXXXXLLXXXXXXXXXXXXXX/XXXXXXXXXXXXXXXXXXXXXXXX", Rows(edited, "Coll"));
        Assert.Contains($"left out of --like 1,4,23,5, since it is terrain of another kind: {Land}:{Id('7')} at 1,8,23,1. If you mean", output);
        Assert.Contains(" on Front", output.Split('\n').Single(l => l.StartsWith("the example lacks some of the tiles, which came from ")));
        Assert.Contains("these got the tile without one:\n    3: 16-17\n    4: 18\n", output);
        // The way the map does it.
        Assert.Contains("the example has separate blocks there instead, each with its own edges, as at 6,6. These lines", output);
        Assert.Contains("\n  block --like 5,5,3,3 --box 15,4,5,2 --to-layer Art --no-join\n  block --like 5,5,3,3 --box 15,3,4,3 --to-layer Art --no-join\n  block --like 5,5,3,3 --box 16,2,2,4 --to-layer Art --no-join", output);
    }

    [Fact]
    public void TheBlocksToUseHaveNoWaterInThem()
    {
        // The water between the first two has an edge on both sides, as a block does.
        var map = Map(("Art", "................../.acqac.abbc......./.dfpdf.abbc......./.gipgi.deef......./.......ghhi......./.................."), ("Coll", "................../.XXLXX.XXXX......./.XXLXX.XXXX......./.XXLXX.XXXX......./.......XXXX......./.................."));
        Paint(map, "--like 0,0,7,5 --like 6,0,6,6 --at 13,1 --draw ..##|####|####|####");
        Assert.Contains("these got the tile without one", output);
        Assert.Contains("  block --like 7,", output);
        Assert.DoesNotContain("block --like 2,1,", output);
    }

    [Fact]
    public void ACoveredTileGivesARoleWhenTheOneInSightIsAnotherBlock()
    {
        // Row 2 is the top of another block, so only the covered row 3 has the tiles for the inside.
        var map = Map(("Art", "............../.abbc........./.abbc........./.deef........./.ghhi........./............../.abbbbbc....../.deeeeef....../.ghhhhhi....../.............."), ("Front", "............../............../............../.abbc........./............../............../............../............../............../.............."));
        Paint(map, "--like 0,0,6,6 --layer Art --box 8,1,5,4");
        Assert.DoesNotContain("the example lacks", output);
        // The same with the only plain inside behind a ladder.
        map = Map(("Art", "............../.abbbc......../.dbebf......../.ghhhi......../............../.abbbbbc....../.deeeeef....../.ghhhhhi....../.............."), ("Coll", "............../.XXLXX......../.XXLXX......../.XXLXX......../............../.XXXXXXX....../.XXXXXXX....../.XXXXXXX....../.............."));
        Paint(map, "--like 0,0,7,5 --box 8,1,5,3");
        Assert.DoesNotContain("the example lacks", output);
    }

    [Fact]
    public void OneWayCollisionIsOnlyAtTheTop()
    {
        // The ledge behind the hill has its collision in the hill's inner corner.
        const string Hill = "................./...abc.........../...def.........../.absef.........../.ghhhi.........../.................", Hidden = "................./...JJJ.........../................./.JJJ............./................./.................";
        var map = Map(("Back", "................./................./................./.qqq............./................./................."), ("Art", Hill), ("Coll", Hidden));
        Assert.Equal("................./...abc......abc../...def......def../.absef..abbbsef../.ghhhi..ghhhhhi../.................", Paint(map, "--like 0,0,7,6 --layer Art --at 8,1 --draw ....###|....###|#######|#######"));
        Assert.Equal("................./...JJJ......JJJ../................./.JJJ....JJJJ...../................./.................", Rows(edited, "Coll"));
    }

    [Fact]
    public void WallsKeepTheirCollisionWhenTheBottomHasNone()
    {
        var map = Map(("Art", $"{Empty(30, 1)}/.abbbbbbbbbbc................./.deeeeeeeeeef................./.deeeeeeeeeef................./.ghhhhhhhhhhi................./{Empty(30, 1)}"),
            ("Coll", $"{Empty(30, 1)}/.XXXXXXXXXXXX................./.X..........X................./.X..........X................./{Empty(30, 2)}"));
        Paint(map, "--like 0,0,14,6 --at 16,1 --draw #####|#####|#####|#####");
        Assert.Equal($"{Empty(30, 1)}/.XXXXXXXXXXXX...XXXXX........./.X..........X...X...X........./.X..........X...X...X........./{Empty(30, 2)}", Rows(edited, "Coll"));

        // One side that has the collision of something else doesn't make a wall.
        const string Beside = "................./...abc.........../...def.........../.absef.........../.ghhhi.........../.................", Other = "................./...JJJ.........../...J............./.JJJ............./................./.................";
        Paint(Map(("Art", Beside), ("Coll", Other)), "--like 0,0,7,6 --layer Art --at 8,1 --draw ....###|....###|#######|#######");
        Assert.DoesNotContain("J", Rows(edited, "Coll").Split('/')[3][12..]);

        // The corner inside of a step is part of the wall.
        string[] step = ["....abbbc.", "....deeef.", ".abbseeef.", ".deeeeeef.", ".ghhhhhhi."], wall = ["....XXXXX.", "....X...X.", ".XXXX...X.", ".X......X.", ".........."];
        string Twice(string[] rows, bool isTwice) => $"{Empty(20, 1)}/{string.Join("/", rows.Select(r => r + (isTwice ? r : Empty(10, 1))))}/{Empty(20, 1)}";
        Assert.Equal(Twice(step, true), Paint(Map(("Art", Twice(step, false)), ("Coll", Twice(wall, false))), "--like 0,0,10,7 --at 11,1 --draw ...#####|...#####|########|########|########"));
        Assert.Equal(Twice(wall, true), Rows(edited, "Coll"));
    }

    [Fact]
    public void PlainTilesInAnyOrderAreOneTerrain()
    {
        // The inside has 5 and e. 5 is also at the top once, since the map is untidy there, and that is no edge.
        var map = Map(("Art", "............................/.abb5bbc..................../.d5ee5ef..................../.de55e5f..................../.d5ee5ef..................../.dee5eef..................../.ghhhhhi..................../............................"));
        var rows = Paint(map, "--like 0,0,9,8 --box 10,1,16,6");
        Assert.True(rows.Split('/').Skip(2).Sum(r => r[11..].Count(c => c == '5')) > 9, rows);
    }

    [Fact]
    public void ABlockInFrontOfAnotherGivesNoTopToTheInside()
    {
        // The lower block has its own top edge below that of the other. The one at the bottom shows that it is an edge.
        var map = Map(("Art", "................/.abbc.........../.abbc.........../.deef.........../.deef.........../.ghhi.........../................/.abbbbc........./.deeeef........./.ghhhhi........./................"));
        Assert.Equal("................/.abbc..abbbbbbc./.abbc..deeeeeef./.deef..deeeeeef./.deef..deeeeeef./.ghhi..ghhhhhhi./................/.abbbbc........./.deeeef........./.ghhhhi........./................", Paint(map, "--like 0,0,6,7 --box 7,1,8,5"));
    }

    [Fact]
    public void ATileThatIsBothAtTheTopAndInsideStaysInside()
    {
        // Plain brick, 5, with an e here and there.
        var map = Map(("Art", "................/.55555........../.55e55........../.5e5e5........../.55555........../................"));
        Assert.Contains('5', Paint(map, "--like 0,0,7,6 --box 8,1,7,4").Split('/')[3][9..14]);
    }

    [Fact]
    public void TakesWhatTheExampleLacksFromOtherPlacesInTheMapAndNamesThem()
    {
        // The example is the plain pond. Another has the inner corner s, and nothing has t.
        var map = Map(("Art", "kkkkkkkkkkkkkkkkk/kabckkkkkabckkkkk/kdefkkkkaseckkkkk/kghikkkkdeefkkkkk/kkkkkkkkghhikkkkk/kkkkkkkkkkkkkkkkk/kkkkkkkkkkkkkkkkk/kkkkkkkkkkkkkkkkk/kkkkkkkkkkkkkkkkk"));
        Assert.EndsWith("/kkkkkkkkkkkkabbck/kkkkkkkkkkkaseefk/kkkkkkkkkkkghhhik/kkkkkkkkkkkkkkkkk", Paint(map, "--like 0,0,5,5 --at 11,5 --draw .####|#####|#####"));
        Assert.Contains("the example lacks some of the tiles, which came from 7,0,6,6 on Art", output);
        var error = Error("paint", map, "--like 0,0,5,5 --like 7,0,6,6 --at 3,5 --draw ####.|#####|#####");
        Assert.Contains("has no tile for these cells:\n  inner-top-right\n    6: 6\nAdd a --like box around terrain that has inner-top-right", error);
        // Blocks do without, and the lines work.
        var at = error.IndexOf("Without those inner corners it can be made of blocks");
        Assert.True(at > 0, error);
        Cli.Run("batch", map, edited, "--file", Write(error[at..][(error[at..].IndexOf('\n') + 1)..], ".txt"));
        Assert.EndsWith("/kkkabbckkkkkkkkkk/kkkdeeeckkkkkkkkk/kkkghhhikkkkkkkkk/kkkkkkkkkkkkkkkkk", Rows(edited, "Art"));
    }

    [Fact]
    public void NamesTheCellsWhereSomethingElseGetsAHoleOrIsInFront()
    {
        // The ground 7 is also the shadow of the thing above it.
        var map = Map(("Art", "kkkkkkkkkkkk/kabckkkkkkkk/kdefkkkkkkkk/kghikkkkkkkk/kkkkkkkk77kk/kkkkkkkkkkkk/kkkkkkkkkkkk/kkkkkkkkkkkk/777777777777/777777777777/777777777777"), ("Deco", "............/............/............/......~...../............/............/............/............/............/............/............"));
        Paint(map, "--like 0,0,5,5 --box 6,3,3,3");
        Assert.Contains("such as a shadow, that has a hole now; look, and move the shape if so:\n    4: 8\n", output);
        Assert.Contains("what is on Deco stays in front of it here:\n    3: 6", output);
        Paint(map, "--like 0,0,5,5 --box 5,5,3,3");
        Assert.DoesNotContain("hole", output);
        Assert.DoesNotContain("in front", output);
    }

    [Fact]
    public void TheOnlyLayerNeedsNoName() => Assert.Equal("...../.ac../.gi../.....", Paint(MapWith(Set, ("Art", Empty(5, 4))), "--terrain Dirt --box 1,1,2,2"));

    [Fact]
    public void AnOpenSideHasNoEdge()
    {
        var map = MapWith(Set, ("Art", Empty(7, 6)));
        Assert.Equal("......./..abc../.asetc./.deeef./......./.......", Paint(map, "--terrain Dirt --at 1,1 --draw .###|#####|##### --open bottom"));
        // The same again changes nothing.
        Assert.Equal(Rows(edited, "Art"), Rows(Edit("paint", edited, "--terrain Dirt --at 1,1 --draw .###|#####|##### --open bottom"), "Art"));
        Assert.Equal("......./.bb..../.hh..../......./......./.......", Paint(map, "--terrain Dirt --box 1,1,2,2 --open left,right"));
        // A slope can stand on what goes on there.
        Assert.Equal("......./......./.wbc.../......./......./.......", Paint(map, "--terrain Dirt --at 1,2 --draw /## --open bottom"));
        Assert.Contains("--open takes left, right, top and bottom", Error("paint", map, "--terrain Dirt --box 1,1,2,2 --open up"));
    }

    [Theory]
    [InlineData("flat 2, up 2 over 4, flat 2", "....//##|..//####|########|########")]
    [InlineData("flat 2, up 2 over 1, flat 2", "../##|../##|#####|#####")]
    [InlineData("flat 2, gap 2, flat 2, up 1, flat 2", "......##|##..####|##..####")]
    public void AProfileIsADrawing(string profile, string draw)
    {
        var map = MapWith(Set, ("Art", Empty(12, 8)));
        var top = profile.Contains("up") ? 8 - draw.Count(c => c == '|') - 1 : 4;
        var level = profile.Contains("up 2") ? top + 2 : profile.Contains("up 1") ? top + 1 : top;
        var drawn = Paint(map, $"--terrain Dirt --at 1,{top} --draw {draw}");
        Assert.Equal(drawn, Paint(map, $"--terrain Dirt --at 1,{level} --profile \"{profile}\""));
    }

    [Fact]
    public void AProfileCanEndAboveTheMapsBottom()
    {
        var map = MapWith(Set, ("Art", Empty(6, 7)));
        Assert.Equal("....../.abbc./.deef./.ghhi./....../....../......", Paint(map, "--terrain Dirt --at 1,1 --profile \"flat 4\" --down-to 3"));
        Assert.Contains("--profile has \"hop 3\"; it takes flat <wide>", Error("paint", map, "--terrain Dirt --at 1,1 --profile \"flat 1, hop 3\""));
        Assert.Contains("has no steady slope in whole cells; 2 or 4 wide has one", Error("paint", map, "--terrain Dirt --at 1,4 --profile \"up 2 over 3\""));
        Assert.Contains("cells; 1 or 3 wide has one", Error("paint", map, "--terrain Dirt --at 1,4 --profile \"up 3 over 2\""));
        Assert.Contains("reaches 6,1, outside the 6x7 map; it starts at 1,1", Error("paint", map, "--terrain Dirt --at 1,1 --profile \"flat 9\""));
        Assert.Contains("the ground is at row 5, below row 4", Error("paint", map, "--terrain Dirt --at 1,1 --profile \"down 4, flat 1\" --down-to 4"));
    }

    [Theory]
    [InlineData("flat 3, gap 3, flat 3", 2, "###...###|###...###|###...###|###...###")]
    [InlineData("flat 3, down 2, flat 6", 2, "###......|###......|#########|#########")]
    [InlineData("flat 3, down 2 over 2, flat 4", 2, "###......|###\\\\.....|####\\\\....|#########")]
    public void AProfileClearsTheGroundAboveIt(string profile, int top, string draw)
    {
        if (profile.Contains("over")) draw = "###......|###......|#########|#########".Replace("###......|###......", "###\\.....|####\\....");
        const string art = "........./..xy...../abbbbbbbc/deeeeeeef/deeeeeeef/ghhhhhhhi";
        var ground = MapWith(Set, ("Art", art.Replace("..xy.....", ".........")), ("Coll", "........./........./XXXXXXXXX/XXXXXXXXX/XXXXXXXXX/XXXXXXXXX"), ("Deco", "........./....k..../....k..../........./........./........."));
        var painted = Edit("paint", ground, $"--terrain Dirt --to-layer Art --at 0,{top} --profile \"{profile}\"");
        var (tiles, collision) = (Rows(painted, "Art"), Rows(painted, "Coll"));
        var want = "........./........./" + draw.Replace('|', '/');
        string Shape(string rows) => string.Concat(rows.Select(c => c is '/' or '.' ? c : '#'));
        Assert.Equal(want.Replace('\\', '#'), Shape(tiles));
        Assert.Equal(want.Replace('\\', '#'), Shape(collision));
        Assert.Equal("........./....k..../....k..../........./........./.........", Rows(painted, "Deco"));
        Assert.Contains("of the ground that was here above the surface or in a gap", output);
    }

    [Fact]
    public void AProfileLeavesWhatHangsAboveItAndIsBelowItsLastRow()
    {
        var map = MapWith(Set, ("Art", "....../.abbc./.ghhi./....../abbbbc/deeeef/deeeef/ghhhhi"));
        Assert.Equal("....../.abbc./.ghhi./....../bc..ab/ef..de/dtbbsf/ghhhhi", Paint(map, "--terrain Dirt --at 0,4 --profile \"flat 2, gap 2, flat 2\" --down-to 5"));
        Assert.Contains("left 8 cells of it that hang above the surface", output);
    }

    [Fact]
    public void AProfileKnowsOldGroundByTilesThatTheExampleLacks()
    {
        // The old ground has steps with an inner corner s, which the hill of the example has not.
        var map = Map(("Art", "................../.abc............../.def............../.ghi............../................../................../................../..........abbbbbbb/.....abbbbseeeeeee/bbbbbseeeeeeeeeeee/eeeeeeeeeeeeeeeeee"));
        var rows = Rows(Edit("paint", map, "--like 0,0,5,5 --at 0,9 --profile \"flat 4, up 1, flat 4, gap 3, flat 7\""), "Art").Split('/');
        Assert.All(rows[6..], r => Assert.Equal("...", r[8..11]));
        Assert.Contains("the example lacks some of the tiles, which came from", output);
        Assert.Contains("of the ground that was here above the surface or in a gap:\n    7: 10-17\n    8: 8-10\n    9: 8-10\n    10: 8-10\n", output);
        // The same without the wall.
        rows = Rows(Edit("paint", map, "--like 0,0,5,5 --at 0,9 --profile \"flat 8, gap 3, flat 7\""), "Art").Split('/');
        Assert.Equal("bbbbbbbc...abbbbbb/eeeeeeef...deeeeee", string.Join("/", rows[9..]));
    }

    [Fact]
    public void AProfileNamesTilesInAGapThatTheTerrainDoesNotKnow()
    {
        var map = MapWith(Set, ("Art", "........./....p..../bbbbbbbbb/eeeekeeee/eeeeeeeee"));
        Assert.Equal("........./....p..../bbc...abb/eef.k.dee/eef...dee", Paint(map, "--terrain Dirt --at 0,2 --profile \"flat 3, gap 3, flat 3\""));
        Assert.Contains($"left these other tiles beside the cleared cells: {Set}:{Id('p')}, {Set}:{Id('k')}. If they are the same terrain, give them roles too:\n    1: 4\n    3: 4", output);
        // The ground around a lake or on a filled layer isn't named.
        Paint(MapWith(Set, ("Art", "kkkkkkkkk/kkkkkkkkk/bbbbbbbbb/eeeeeeeee/eeeeeeeee")), "--terrain Dirt --at 0,2 --profile \"flat 3, gap 3, flat 3\"");
        Assert.DoesNotContain("left these other tiles", output);
    }

    [Theory]
    // A slope that is three wide.
    [InlineData("--at 1,2 --draw ///#", "--at 2,2 --draw '\n//#'")]
    [InlineData("--at 1,1 --draw \"..//##|///###\"", "--at 1,1 --draw '\n..//##\n//####'")]
    // Terrain that is one cell high, also where cells are erased.
    [InlineData("--erase 0,0,9,3 --at 1,1 --draw \"####.|###..\"", "--at 0,0 --draw '\n---------\n-####----\n-####----'")]
    [InlineData("--at 1,1 --draw \"####.|###..\"", "--at 1,1 --draw '\n####\n####'")]
    // A slope without the ground that it leads to.
    [InlineData("--at 1,2 --draw /.", "--at 1,2 --draw '\n/#'")]
    public void ARefusalShowsTheNearestShapeThatHasTiles(string options, string nearest)
    {
        var map = MapWith(Set, ("Art", Floor));
        var error = Error("paint", map, $"--terrain Dirt {options}");
        Assert.True(error.Contains($"The nearest shape that it has tiles for, instead of --draw, --profile, --box and --erase:\n{nearest}"), error);
        Paint(map, $"--terrain Dirt {nearest.Replace("'", "\"")}");
    }

    [Fact]
    public void EachRowOfALongSlopeThatIsTooGentleGetsOneThatHasTiles()
    {
        var map = MapWith(Set, ("Art", Empty(20, 8)));
        string[] rows = ["............////##", "......./////######", "../////###########", "##################", "##################"];
        var error = Error("paint", map, $"--terrain Dirt --to-layer Art --at 1,2 --draw {string.Join("|", rows)}");
        Assert.Contains("\n..............//##\n..........//######\n.....//###########\n######", error);
    }

    [Fact]
    public void SaysWhatACellBelowASlopeNeeds() =>
        Assert.Contains("  under a slope, left\n    4: 2\nThe cell below a slope with a tile of its own there needs terrain on all sides", Error("paint", MapWith(Set, ("Art", Empty(9, 6))), "--terrain Dirt --to-layer Art --at 2,3 --draw //##|####|####"));
}

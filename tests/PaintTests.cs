using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>paint, on maps drawn with a letter per cell.</summary>
public class PaintTests : LetterMaps
{
    // abc/def/ghi are the corners, sides and inside, s t u v the inner corners top left, top right, bottom left and bottom right.
    // Slopes: w up and x down in one cell, y and z up and 0 and 1 down over two cells, 3 and 4 up over two rows. 2 goes below y and z.
    // k is the ground around it from above.
    static string Tileset(params string[] more)
    {
        var file = Write("""<tileset name="x" tilewidth="2" tileheight="2" tilecount="32" columns="2"><image source="art.png" width="4" height="64"/></tileset>""", ".tsx");
        foreach (var (tile, polygon) in new[] { ('w', "0,2 2,0 2,2"), ('x', "0,0 2,2 0,2"), ('y', "0,2 2,1 2,2"), ('z', "0,1 2,0 2,2 0,2"), ('0', "0,0 2,1 2,2 0,2"), ('1', "0,1 2,2 0,2"), ('3', "0,2 1,0 2,0 2,2"), ('4', "1,2 2,0 2,2") })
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
        Assert.Equal("abbc..../deetbck./ghueef../..deef../..ghhi../kk......", Paint(map, "--terrain Dirt --to-layer Art --at 1,1 --draw ...##|.####|.####|.####"));
        var (before, after) = (Bytes(map).Split('\n'), Bytes(edited).Split('\n'));
        Assert.Equal(before.Length, after.Length);
        Assert.Equal(4, before.Zip(after).Count(p => p.First != p.Second));
        // The same again changes nothing at all.
        var once = Bytes(edited);
        Cli.Run("paint", edited, edited, "--terrain", "Dirt", "--to-layer", "Art", "--at", "1,1", "--draw", "...##|.####|.####|.####");
        Assert.Equal(once, Bytes(edited));
    }

    [Fact]
    public void ErasesAndGivesTheRestEdges()
    {
        const string pond = "kkkkkkkk/kabbbbck/kdeeeefk/kdeeeefk/kghhhhik/kkkk~kkk";
        Assert.Equal("kkkkkkkk/kabbc..k/kdeetbck/kdeeeefk/kghhhhik/kkkk~kkk", Paint(MapWith(Set, ("Art", pond)), "--terrain Dirt --erase 5,1,2,1"));
        // A tile that isn't the terrain's stays.
        Assert.Equal(".k./c.a/f.d/tbs", Paint(MapWith(Set, ("Art", ".k./bbb/eee/eee")), "--terrain Dirt --at 1,0 --draw -|-|-"));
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
    [InlineData("--box 1,1,2,2 --layer Art", "unknown option --layer")]
    public void RefusesWhatItCantPaint(string options, string message) => Assert.Contains(message, Error("paint", MapWith(Set, ("Art", Floor)), $"--terrain Dirt {options}"));

    [Fact]
    public void NamesTheTerrainsThereAre()
    {
        var map = MapWith(Set, ("Art", Floor));
        Assert.Contains("no tileset has a terrain named Sand. Terrains: Dirt. Store one with", Error("paint", map, "--terrain Sand --box 1,1,2,2"));
        Assert.Contains("pass --to-layer <name>, the layer to paint on. Layers: Art, Deco", Error("paint", MapWith(Set, ("Art", "...../...../...../bbbbb/eeeee"), ("Deco", Empty(5, 5))), "--terrain Dirt --box 1,1,2,2"));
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
    public void PicksByProbabilityAndTheSameEachTime()
    {
        var set = Tileset($"terrain --name Dirt --role {Id('5')}=fill --role {Id('7')}=fill", $"tile --id {Id('5')} --probability 0.25", $"tile --id {Id('7')} --probability 0");
        var map = MapWith(set, ("Art", Empty(40, 40)));
        var rows = Paint(map, "--terrain Dirt --to-layer Art --box 0,0,40,40");
        Assert.InRange(rows.Count(c => c == '5'), 220, 420);
        Assert.DoesNotContain('7', rows);
        Assert.Equal(rows, Paint(map, "--terrain Dirt --to-layer Art --box 0,0,40,40"));
        // Painted again on what is there, nothing changes.
        var once = Bytes(edited);
        Cli.Run("paint", edited, edited, "--terrain", "Dirt", "--box", "0,0,40,40");
        Assert.Equal(once, Bytes(edited));
        // What is there and fits stays, whichever it is.
        Assert.StartsWith("757", Paint(MapWith(set, ("Art", "757e/eeee")), "--terrain Dirt --box 0,0,4,2"));
    }

    [Fact]
    public void TilesWithoutAProbabilityArePickedEquallyOften()
    {
        var rows = Paint(MapWith(Tileset($"terrain --name Dirt --role {Id('5')}=fill --role {Id('7')}=fill"), ("Art", Empty(40, 40))), "--terrain Dirt --box 0,0,40,40");
        Assert.All("e57", tile => Assert.InRange(rows.Count(c => c == tile), 480, 590));
    }

    [Fact]
    public void ATerrainWithoutInnerCornersGetsItsOtherTilesThere()
    {
        var set = Tileset($"terrain --name Dirt {string.Join(" ", "stuv".Select(c => $"--remove {Id(c)}"))}");
        Assert.Equal("....../..abc./.aeef./.ghhi./......", Paint(MapWith(set, ("Art", Empty(6, 5))), "--terrain Dirt --at 1,1 --draw .###|####|####"));
        Assert.Contains("it has no tiles for inner corners, so these got the tile without one:\n    2: 2", output);
    }

    [Fact]
    public void SaysWhichSlopesTheTerrainHas()
    {
        var map = MapWith(Tileset($"terrain --name Dirt {string.Join(" ", "wz34y".Select(c => $"--remove {Id(c)}"))}"), ("Art", Floor));
        Assert.Contains("It has none that go up to the right at all", Error("paint", map, "--terrain Dirt --at 1,2 --draw /#"));
        Assert.Contains("It has them 1 wide and 1 high, 2 wide and 1 high; draw one of those", Error("paint", map, "--terrain Dirt --at 1,2 --draw #\\\\\\"));
    }

    [Fact]
    public void ChangesOnlyTheLayerItPaintsOn()
    {
        // Collision goes with the old ground, and the new ground and the pit leave it alone.
        const string solid = "........./........./........./XXXXXXXXX/XXXXXXXXX";
        var map = MapWith(Set, ("Art", Floor), ("Coll", solid));
        Assert.Equal("........./........./.abc...../bsetc.abb/eeeef.dee", Paint(map, "--terrain Dirt --to-layer Art --box 1,2,3,1 --erase 5,3,1,2"));
        Assert.Equal(solid, Rows(edited, "Coll"));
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
    public void WorksInABatchWithRowsSeparatedByBars()
    {
        var lines = Write("paint --terrain Dirt --at 1,2 --draw './#\\'\npaint --terrain Dirt --at 5,2 --draw '/#\\'\n", ".txt");
        Cli.Run("batch", MapWith(Set, ("Art", Floor)), edited, "--file", lines);
        Assert.Equal("........./........./..wbxwbx./bbeeeeeeb/eeeeeeeee", Rows(edited, "Art"));
    }

    [Fact]
    public void NamesTheCellsWhereSomethingElseIsInFront()
    {
        var map = MapWith(Set, ("Art", Empty(9, 6)), ("Deco", "........./........./...~...../........./........./........."));
        Paint(map, "--terrain Dirt --to-layer Art --box 2,1,3,3");
        Assert.Contains("what is on Deco stays in front of it here:\n    2: 3", output);
        Paint(map, "--terrain Dirt --to-layer Art --box 5,3,3,3");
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
        Assert.Equal("......./.ac..../.df..../......./......./.......", Paint(map, "--terrain Dirt --box 1,1,2,2 --open bottom"));
        Assert.Equal("......./.df..../.gi..../......./......./.......", Paint(map, "--terrain Dirt --box 1,1,2,2 --open top"));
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
        var tiles = Rows(painted, "Art");
        var want = "........./........./" + draw.Replace('|', '/');
        string Shape(string rows) => string.Concat(rows.Select(c => c is '/' or '.' ? c : '#'));
        Assert.Equal(want.Replace('\\', '#'), Shape(tiles));
        Assert.Equal(Rows(ground, "Coll"), Rows(painted, "Coll"));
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
    public void AProfileLeavesOtherTilesInAGap()
    {
        var map = MapWith(Set, ("Art", "........./....p..../bbbbbbbbb/eeeekeeee/eeeeeeeee"));
        Assert.Equal("........./....p..../bbc...abb/eef.k.dee/eef...dee", Paint(map, "--terrain Dirt --at 0,2 --profile \"flat 3, gap 3, flat 3\""));
    }

    [Fact]
    public void SaysWhatACellBelowASlopeNeeds() =>
        Assert.Contains("  under a slope, left\n    4: 2\nThe cell below a slope with a tile of its own there needs terrain on all sides", Error("paint", MapWith(Set, ("Art", Empty(9, 6))), "--terrain Dirt --to-layer Art --at 2,3 --draw //##|####|####"));
}

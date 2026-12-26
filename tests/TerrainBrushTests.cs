using System.Text.RegularExpressions;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>paint with terrain sets as Tiled makes them: corner, edge and mixed sets, with one or several colors.</summary>
/// <remarks>The expected cells follow from Tiled's rules, written as the colors at the corners or sides of the cells.</remarks>
public class TerrainBrushTests : LetterMaps
{
    static string Wangset(string type, string colors, IEnumerable<string> wangIds, string name = "Land") =>
        $"<wangset name=\"{name}\" type=\"{type}\" tile=\"-1\">" + string.Concat(colors.Split(' ').Select(c => $"<wangcolor name=\"{c.Split(':')[0]}\" color=\"#ff0000\" tile=\"-1\" probability=\"{(c.Contains(':') ? c.Split(':')[1] : "1")}\"/>")) +
        string.Concat(wangIds.Select((w, i) => $"<wangtile tileid=\"{i}\" wangid=\"{w}\"/>")) + "</wangset>";

    /// <param name="before">What goes before the terrain sets: transformations, and tiles with a probability.</param>
    static string Tileset(string wangsets, string before = "") => Path.GetFileNameWithoutExtension(Write(
        $"<tileset name=\"x\" tilewidth=\"2\" tileheight=\"2\" tilecount=\"32\" columns=\"2\">{(before.StartsWith("<trans") ? before : "")}<image source=\"art.png\" width=\"4\" height=\"64\"/>{(before.StartsWith("<trans") ? "" : before)}<wangsets>{wangsets}</wangsets></tileset>", ".tsx"));

    /// <summary>The colors at a tile's corners, written top left, top right, bottom left, bottom right, as a wangid.</summary>
    static string Corners(string c) => $"0,{c[1]},0,{c[3]},0,{c[2]},0,{c[0]}";

    /// <summary>The colors at a tile's sides, written top, right, bottom, left.</summary>
    static string Sides(string c) => $"{c[0]},0,{c[1]},0,{c[2]},0,{c[3]},0";

    static string[] All(string colors) => [.. from a in colors from b in colors from c in colors from d in colors select $"{a}{b}{c}{d}"];

    static string Empty(int width, int height, char fill = '.') => string.Join("/", Enumerable.Repeat(new string(fill, width), height));

    /// <summary>The cells whose tiles have these colors at their corners. A row of the picture is a row of corners, so it has one more each way than the map has cells.</summary>
    /// <param name="codes">The corners of tile a, b and so on. Without any color a cell is empty.</param>
    static string Cells(string[] codes, string picture)
    {
        var rows = picture.Split('/');
        return string.Join("/", Enumerable.Range(0, rows.Length - 1).Select(y => string.Concat(Enumerable.Range(0, rows[0].Length - 1).Select(x =>
            Letters[1 + Array.IndexOf(codes, $"{rows[y][x]}{rows[y][x + 1]}{rows[y + 1][x]}{rows[y + 1][x + 1]}")]))));
    }

    string Paint(string map, string options)
    {
        var rows = Rows(Edit("paint", map, options), "Art");
        // The same again changes nothing.
        var once = Bytes(edited);
        var said = output;
        Edit("paint", edited, options);
        Assert.Equal(once, Bytes(edited));
        output = said;
        return rows;
    }

    /// <summary>Grass that ends in nothing.</summary>
    static readonly string[] Grass = [.. All("01").Where(c => c != "0000")];

    [Theory]
    [InlineData("corner")]
    // A mixed set whose color is only at corners.
    [InlineData("mixed")]
    public void ACornerSetHasTheTransitionAroundTheShape(string type)
    {
        var map = MapWith(Tileset(Wangset(type, "Grass", Grass.Select(Corners))), ("Art", Empty(7, 5)));
        // Every drawn cell has the color at all of its corners.
        Assert.Equal(Cells(Grass, "00000000/00000000/00111000/00111100/00001100/00000000"), Paint(map, "--terrain Land --at 2,2 --draw ##.|..#"));
        // Erased cells have none, and the cells around lose theirs there.
        Assert.Equal(Cells(Grass, "00000000/01111110/01100110/01100110/01111110/00000000"),
            Paint(MapWith(Tileset(Wangset(type, "Grass", Grass.Select(Corners))), ("Art", Cells(Grass, "00000000/01111110/01111110/01111110/01111110/00000000"))), "--terrain Land --erase 3,2,1,1"));
    }

    [Fact]
    public void ACornerSetGoesOnPastTheMap() =>
        Assert.Equal(Cells(Grass, "1110/1110/0000"), Paint(MapWith(Tileset(Wangset("corner", "Grass", Grass.Select(Corners))), ("Art", Empty(3, 2))), "--terrain Land --box 0,0,2,1"));

    // Sand is 1, dirt 2 and stone 3. Dirt and stone have no tile in common.
    static readonly string[] Ground = [.. All("12"), .. All("13").Where(c => c != "1111")];
    static readonly string GroundSet = Tileset(Wangset("corner", "Sand Dirt Stone", Ground.Select(Corners)));

    [Fact]
    public void ColorsWithoutATileInCommonGetTheOneBetweenThem() =>
        Assert.Equal(Cells(Ground, "333333333/333333333/331111333/331221333/331221333/331111333/333333333/333333333"),
            Paint(MapWith(GroundSet, ("Art", Cells(Ground, string.Join("/", Enumerable.Repeat("333333333", 8))))), "--terrain Land --color Dirt --box 3,3,1,1"));

    [Fact]
    public void AColorIsNamedOrNumbered()
    {
        var map = MapWith(GroundSet, ("Art", Empty(3, 2, Letters[1])));
        Assert.Contains("terrain Land has 3 colors; pass --color with the one to paint. Colors: Sand, Dirt, Stone", Error("paint", map, "--terrain Land --box 0,0,1,1"));
        Assert.Contains("terrain Land has no color Mud. Colors: Sand, Dirt, Stone", Error("paint", map, "--terrain Land --color Mud --box 0,0,1,1"));
        Assert.Equal(Paint(map, "--terrain Land --color Stone --box 0,0,1,1"), Paint(map, "--terrain Land --color 3 --box 0,0,1,1"));
        Assert.Contains("terrain Land, color Stone, on Art", output);
        // Tiled names a new color with nothing, and lets two have one name.
        var unnamed = MapWith(Tileset(Wangset("corner", "Sand :1 Rock Rock", Ground.Select(Corners))), ("Art", Empty(3, 2, Letters[1])));
        Assert.Contains("Colors: Sand, 2, 3, 4", Error("paint", unnamed, "--terrain Land --box 0,0,1,1"));
        Assert.Contains("--color Rock can be the colors 3 and 4", Error("paint", unnamed, "--terrain Land --color Rock --box 0,0,1,1"));
    }

    // a and c are a road's ends, b goes across and e down, d f g i are its bends, h k the forks up and down, p the crossing.
    static readonly string[] Road = ["0100", "0101", "0001", "0110", "1010", "0011", "1100", "1101", "1001", "1000", "0010", "0111", "1111"];

    static char Tile(string code) => Letters[1 + Array.IndexOf(Road, code)];

    [Fact]
    public void AnEdgeSetGoesFromEachDrawnCellToTheNext()
    {
        var map = MapWith(Tileset(Wangset("edge", "Road", Road.Select(Sides))), ("Art", Empty(6, 4)));
        var (end, across, down) = (Tile("0100"), Tile("0101"), Tile("1010"));
        var painted = Paint(map, "--terrain Land --at 1,0 --draw ####|..#.|..#.");
        Assert.Equal($".{end}{across}{Tile("0111")}{Tile("0001")}./...{down}../...{Tile("1000")}../......", painted);
        // On from the road's last cell, which turns into a bend. The rest of the road stays.
        var longer = MapWith(Tileset(Wangset("edge", "Road", Road.Select(Sides))), ("Art", painted));
        Assert.Equal($".{end}{across}{Tile("0111")}{Tile("0001")}./...{down}../...{Tile("1100")}{Tile("0001")}./......", Paint(longer, "--terrain Land --at 3,2 --draw ##"));
        // Erasing a cell makes ends of those beside it.
        Assert.Equal($".{Tile("0100")}{Tile("0001")}.../...{Tile("0010")}../...{Tile("1000")}../......", Paint(longer, "--terrain Land --at 3,0 --draw --"));
        Assert.Contains("goes from a cell to the next one, and these have none beside them:\n    1: 1\nDraw at least two #", Error("paint", map, "--terrain Land --at 1,1 --draw #"));
    }

    [Fact]
    public void AnEdgeSetWithSeveralColorsKeepsTheOtherSides()
    {
        // A road across, 1, and a track down, 2.
        string[] codes = ["0101", "2020", "2121", "0020", "2000"];
        var map = MapWith(Tileset(Wangset("edge", "Road Track", codes.Select(Sides))), ("Art", "...../aaaaa/....."));
        Assert.Equal("..d../aacaa/..e..", Paint(map, "--terrain Land --color Track --box 2,0,1,3"));
    }

    [Fact]
    public void AMixedSetWithSeveralColorsMatchesSidesAndCorners()
    {
        // Water, 2, in grass, 1: wangids start at the top and go clockwise.
        string[] pond = ["1,1,1,2,1,1,1,1", "1,1,1,2,2,2,1,1", "1,1,1,1,1,2,1,1", "1,2,2,2,1,1,1,1", "2,2,2,2,2,2,2,2", "1,1,1,1,1,2,2,2", "1,2,1,1,1,1,1,1", "2,2,1,1,1,1,1,2", "1,1,1,1,1,1,1,2", "1,1,1,1,1,1,1,1"];
        var map = MapWith(Tileset(Wangset("mixed", "Grass Water", pond)), ("Art", Empty(6, 5, 'p')));
        Assert.Equal("pppppp/pabbcp/pdeefp/pghhip/pppppp", Paint(map, "--terrain Land --color Water --box 2,2,2,1"));
    }

    [Fact]
    public void AMixedSetWithOneColorIsPaintedByRolesWithOrWithoutTheColor()
    {
        // In terms of roles the shape itself has the edges.
        string[] block = ["0,0,1,1,1,0,0,0", "0,0,1,1,1,1,1,0", "0,0,0,0,1,1,1,0", "1,1,1,1,1,0,0,0", "1,1,1,1,1,1,1,1", "1,0,0,0,1,1,1,1", "1,1,1,0,0,0,0,0", "1,1,1,0,0,0,1,1", "1,0,0,0,0,0,1,1"];
        var map = MapWith(Tileset(Wangset("mixed", "Grass", block)), ("Art", Empty(5, 5)));
        Assert.Equal("...../.abc./.def./.ghi./.....", Paint(map, "--terrain Land --box 1,1,3,3"));
        Assert.Equal("...../.abc./.def./.ghi./.....", Paint(map, "--terrain Land --color Grass --box 1,1,3,3"));
        Assert.Contains("has no color Mud. Colors: Grass", Error("paint", map, "--terrain Land --color Mud --box 1,1,3,3"));
    }

    [Fact]
    public void CellsAroundTheShapeWithoutATileStayAndAreNamed()
    {
        // Sand never ends in nothing here.
        Assert.Equal("...../..a../.....", Paint(MapWith(GroundSet, ("Art", Empty(5, 3))), "--terrain Land --color Sand --box 2,1,1,1"));
        Assert.Contains("no tile of the set fits these cells beside the shape, so they stay as they were, as with Tiled's brush:\n    0: 1-3\n    1: 1,3\n    2: 1-3", output);
        // Another tileset's or terrain's tile there stays too.
        Assert.Equal("7..../.7a../.....", Paint(MapWith(Tileset(Wangset("corner", "Sand", ["0,1,0,1,0,1,0,1"])), ("Art", "7..../.7.../.....")), "--terrain Land --box 2,1,1,1"));
    }

    [Fact]
    public void ADrawnCellWithoutATileIsRefused()
    {
        var map = MapWith(Tileset(Wangset("corner", "Sand Dirt", new[] { "1111", "1122" }.Select(Corners))), ("Art", Empty(4, 3, 'a')));
        Assert.Contains("terrain Land has no tile for these cells:\n  color Dirt at top right, bottom right, bottom left, top left\n    1: 1-2\n", Error("paint", map, "--terrain Land --color Dirt --box 1,1,2,1"));
    }

    [Fact]
    public void TilesOfOtherTerrainAroundTheShapeAreReplacedAndNamed()
    {
        var map = MapWith(Tileset(Wangset("corner", "Grass", Grass.Select(Corners))), ("Art", "7..../...../....."), ("Deco", "...../..~../....."));
        Assert.Equal(Cells(Grass, "000000/011000/011000/000000"), Paint(map, "--terrain Land --to-layer Art --box 1,1,1,1"));
        Assert.Contains("replaced 1 cells of other tiles: ", output);
        Assert.Contains("what is on Deco stays in front of it here:\n    1: 2", output);
        // An erased cell keeps a tile that isn't the terrain's.
        Assert.Equal("7..../...../.....", Paint(map, "--terrain Land --to-layer Art --erase 0,0,1,1"));
    }

    [Fact]
    public void PicksByTheProbabilityOfTheTileTimesThatOfItsColors()
    {
        // Three tiles are full of sand: a, b with a quarter of its probability, and c with none.
        var tiles = "<tile id=\"1\" probability=\"0.25\"/><tile id=\"2\" probability=\"0\"/>";
        var rows = Paint(MapWith(Tileset(Wangset("corner", "Sand", new[] { "1111", "1111", "1111" }.Select(Corners)), tiles), ("Art", Empty(40, 40))), "--terrain Land --box 0,0,40,40");
        Assert.InRange(rows.Count(c => c == 'b'), 220, 420);
        Assert.DoesNotContain('c', rows);
        // What is there and fits stays, whichever it is.
        Assert.Equal("cba", Paint(MapWith(Tileset(Wangset("corner", "Sand", new[] { "1111", "1111", "1111" }.Select(Corners)), tiles), ("Art", "cb.")), "--terrain Land --box 0,0,3,1"));

        // Down a track through snow, the sides become grass or sand, which are as close to snow as each other. Sand is half as likely at each of the two sides.
        string[] codes = ["1212", "1313", "4242", "4343", "4444"];
        rows = Paint(MapWith(Tileset(Wangset("edge", "Track Grass Sand:0.5 Snow", codes.Select(Sides))), ("Art", Empty(1, 400, 'e'))), "--terrain Land --color Track --box 0,0,1,400");
        Assert.Equal(400, rows.Count(c => c is 'a' or 'b'));
        Assert.InRange(rows.Count(c => c == 'b'), 50, 115);
    }

    [Theory]
    [InlineData("Dirt", "<tile id=\"1\" probability=\"0\"/>")]
    [InlineData("Dirt:0", "")]
    public void ATileThatIsNeverPickedIsStillTheOneThatFits(string dirt, string tiles)
    {
        var map = MapWith(Tileset(Wangset("corner", $"Sand {dirt}", new[] { "1111", "2222" }.Select(Corners)), tiles), ("Art", Empty(3, 3, 'a')));
        Assert.Contains("tiles that would fit but are never picked, since their probability or their color's is 0: 1\n", Error("paint", map, "--terrain Land --color Dirt --box 1,1,1,1"));
        // Where it is already, it counts as dirt.
        Assert.Equal("aba", Paint(MapWith(Path.GetFileNameWithoutExtension(Regex.Match(Bytes(map), "source=\"([^\"]*)").Groups[1].Value), ("Art", "aba")), "--terrain Land --color Dirt --box 1,0,1,1"));
    }

    [Theory]
    // a has grass at the bottom right corner and b at both bottom ones.
    [InlineData("hflip=\"1\" vflip=\"1\" rotate=\"0\"", "abcdefghi", "a b aH g e gH aV bV aHV")]
    [InlineData("hflip=\"0\" vflip=\"0\" rotate=\"1\"", "ab..e....", "a b aHD bVD e bHD aVD bHV aHV")]
    public void MirroredAndTurnedTilesAreUsedWhereTheTilesetAllowsThem(string allowed, string has, string expected)
    {
        string[] codes = ["0001", "0011", "", "", "1111", "", has[6] == 'g' ? "0101" : "", "", ""];
        var set = Wangset("corner", "Grass", codes.Select(c => c == "" ? "0,0,0,0,0,0,0,0" : Corners(c)));
        var map = MapWith(Tileset(set, $"<transformations {allowed} preferuntransformed=\"1\"/>"), ("Art", Empty(3, 3)));
        Edit("paint", map, "--terrain Land --box 1,1,1,1");
        var gids = Regex.Match(Bytes(edited), "csv\">\n([^<]*)\n<").Groups[1].Value.Replace("\n", "").Split(',').Select(uint.Parse);
        Assert.Equal(expected, string.Join(" ", gids.Select(g => $"{Letters[(int)(g & 0x1fffffff)]}{((g & H) != 0 ? "H" : "")}{((g & V) != 0 ? "V" : "")}{((g & D) != 0 ? "D" : "")}")));
        var once = Bytes(edited);
        Edit("paint", edited, "--terrain Land --box 1,1,1,1");
        Assert.Equal(once, Bytes(edited));
    }

    [Theory]
    [InlineData("1", 0, 0)]
    [InlineData("0", 700, 900)]
    public void AMirroredTileIsAsLikelyAsThePlainOneUnlessThatIsPreferred(string prefer, int least, int most)
    {
        var map = MapWith(Tileset(Wangset("corner", "Sand", [Corners("1111")]), $"<transformations hflip=\"1\" vflip=\"0\" rotate=\"0\" preferuntransformed=\"{prefer}\"/>"), ("Art", Empty(40, 40)));
        Edit("paint", map, "--terrain Land --box 0,0,40,40");
        Assert.InRange(Regex.Matches(Bytes(edited), $"\\b{1 | H}\\b").Count, least, most);
    }

    [Fact]
    public void AGapThatALaterStrokeCanFillIsFilledAtOnce()
    {
        // One stroke in Tiled leaves two cells at the left: "bcccc." and ".aaaa." are the second and third row. The next stroke fills them.
        var map = MapWith(Tileset(Wangset("corner", "Grass", new[] { "1111", "1001", "0011" }.Select(Corners))), ("Art", Empty(6, 5)));
        Assert.Equal("....../ccccc./aaaaa./aaaaa./aaaaa.", Paint(map, "--terrain Land --box 2,2,1,1"));
    }

    [Fact]
    public void WhatNeedsRolesIsRefused()
    {
        var map = MapWith(GroundSet, ("Art", Empty(4, 3, 'a')));
        Assert.Contains("--profile is for terrain whose tiles have roles, and those of Land have none", Error("paint", map, "--terrain Land --color Dirt --at 0,1 --profile \"flat 2\""));
        Assert.Contains("--open is for terrain whose tiles have roles", Error("paint", map, "--terrain Land --color Dirt --box 1,1,1,1 --open top"));
        Assert.Contains("terrain Land has no slopes, so --draw takes no / for it", Error("paint", map, "--terrain Land --color Dirt --at 0,1 --draw /#"));
        var twice = MapWith(Tileset(Wangset("corner", "Sand", ["0,1,0,1,0,1,0,1"]) + Wangset("edge", "Road", ["1,0,1,0,1,0,1,0"])), ("Art", Empty(4, 3)));
        Assert.Contains("has several terrain sets named Land; rename one in Tiled first", Error("paint", twice, "--terrain Land --box 1,1,1,1"));
    }

    [Fact]
    public void ListsAndPicturesDoNotTakeTheseSetsForRolesOrSlopes()
    {
        // A color above the first at the top or bottom means a slope in the sets of slopes that "terrain" writes, and nothing here.
        var file = Path.Combine(Path.GetDirectoryName(SmallTileset)!, Tileset(Wangset("edge", "Road Track", new[] { "2020", "0121" }.Select(Sides), "Ways") + Wangset("corner", "Sand", ["0,1,0,1,0,1,0,1"], "Dune slopes")) + ".tsx");
        Assert.Equal("Ways: 2 tiles, a set of the type edge made in Tiled, without roles. Colors: Road, Track\n\"Dune slopes\": 1 tiles, a set of the type corner made in Tiled, without roles. Colors: Sand", Cli.Run("terrain", file));
        Assert.Contains("0 Ways=[2,0,0,0,2,0,0,0] \"Dune slopes\"=[0,1,0,1,0,1,0,1]", Cli.Run("tileset", file));
        Assert.All(WangSet.AllOf(new TsxFile(file)), s => Assert.Empty(s.Under));
        Assert.Equal("...../.a.../.....", Paint(MapWith(Path.GetFileNameWithoutExtension(file), ("Art", Empty(5, 3))), "--terrain \"Dune slopes\" --box 1,1,1,1"));
    }
}

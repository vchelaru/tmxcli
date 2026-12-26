using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>paint, where the example or the map mixes several tiles of one role. 5 is a tuft, 6 a stone, 1 and 2 the halves of a wide stone, 3 and 4 stand on the ground.</summary>
public class TileMixTests : LetterMaps
{
    const string Top = "ab5bbb6bb12bbb5bbbb6bbb5bbc";

    static string Dots(int count) => new('.', count);

    /// <summary>A hill with a mixed top on the left, room for one more on the right, and what stands on the hill.</summary>
    static string Hill(string top = Top, string standing = "", string layer = "Deco", int room = 60)
    {
        var (width, body) = (top.Length, $"d{new string('e', top.Length - 2)}f");
        var things = Dots(1) + standing + Dots(width - standing.Length + room + 1);
        var none = Dots(width + room + 2);
        string Row(string s) => $".{s}{Dots(room + 1)}";
        var art = $"{none}/{(layer == "Art" ? things : none)}/{Row(top)}/{Row(body)}/{Row(body)}";
        (string, string)[] layers = [("Art", art), ("Collision", $"{none}/{none}/{string.Join("/", Enumerable.Repeat(Row(new('X', width)), 3))}")];
        return Map(layer == "Art" ? layers : [.. layers, (layer, $"{none}/{things}/{none}/{none}/{none}")]);
    }

    string Paint(string map, string options) => Rows(Edit("paint", map, options), "Art");

    /// <summary>What was painted to the right of the hill, without its corners.</summary>
    static string New(string rows, int row = 2) => rows.Split('/')[row][29..].Trim('.')[1..^1];

    const string Like = "--like 0,1,29,4", Right = "--box 30,2,57,3";

    [Fact]
    public void MixesAsTheExampleDoesAndKeepsWhatIsMadeOfSeveralTilesWhole()
    {
        var map = Hill();
        var top = New(Paint(map, $"{Like} {Right}"));
        Assert.Equal(55, top.Length);
        Assert.InRange(top.Count(c => c == '5'), 3, 12);
        Assert.InRange(top.Count(c => c == '6'), 1, 9);
        Assert.Contains("12", top);
        Assert.DoesNotContain('1', top.Replace("12", ""));
        Assert.DoesNotContain('2', top.Replace("12", ""));
        Assert.Contains($"mixed these tiles:\n  top, as the example has them: {Land}:1 x{top.Count(c => c == 'b')}, ", output);
        Assert.Equal(top, New(Paint(map, $"{Like} {Right}")));
        // On every width, also where the last cell has no room for the second half.
        for (var width = 3; width < 30; width++)
            Assert.DoesNotContain(New(Paint(map, $"{Like} --box 30,2,{width},3")).Replace("12", ""), c => c is '1' or '2');
    }

    [Fact]
    public void RunsAreAsLongAsInTheExample()
    {
        var top = New(Paint(Hill("abbbbbb555555bbbbbbb55555bc"), $"{Like} {Right}"));
        // Tiles picked one by one would change every second or third cell.
        Assert.InRange(top.Zip(top.Skip(1)).Count(p => p.First != p.Second), 2, 16);
    }

    [Fact]
    public void GroundThatIsPaintedAgainKeepsItsTiles()
    {
        var map = Hill();
        Paint(map, $"{Like} --box 1,2,27,3");
        Assert.Equal(Bytes(map), Bytes(edited));
        // Longer now. Only the end that isn't one any more changes.
        Assert.StartsWith("." + Top[..^1], Paint(map, $"{Like} --box 1,2,40,3").Split('/')[2]);
        // The other half of a stone that is cut goes too, and nothing else.
        var cut = Paint(map, $"{Like} --erase 7,2,3,3").Split('/')[2];
        Assert.Equal(".ab5bbc...a", cut[..11]);
        Assert.DoesNotContain('2', cut);
        Assert.Equal(Top[11..], cut[12..28]);
    }

    [Fact]
    public void ThingsInTheGroundThatAreTwoHighStayWhole()
    {
        // 1 and 2 are above each other, and so are the tiles of a rock, tu over vw.
        var map = Map(("Art", $"{Dots(69)}/.abbbbbbbbbbbbbbbbbbbbc{Dots(46)}/.deee1eeetueeeee1eeeeef{Dots(46)}/.deee2eeevweeeee2eetuef{Dots(46)}/.deeeee1eeeeeeeeeeevwef{Dots(46)}/.deeeee2eeeeeeeeeeeeeef{Dots(46)}/.ghhhhhhhhhhhhhhhhhhhhi{Dots(46)}/{Dots(69)}"));
        var rows = Paint(map, "--like 0,0,25,8 --box 26,1,42,6").Split('/').Select(r => r[25..]).ToArray();
        Assert.True(string.Concat(rows).Count(c => c is '1' or 't') > 3, string.Join("\n", rows));
        for (var y = 1; y < 7; y++)
            for (var x = 1; x < 43; x++)
            {
                Assert.Equal(rows[y][x] == '1', rows[y + 1][x] == '2');
                Assert.Equal(rows[y][x] == 't', rows[y][x + 1] == 'u');
                Assert.Equal(rows[y][x] == 't', rows[y + 1][x] == 'v');
                Assert.Equal(rows[y][x] == 'u', rows[y + 1][x] == 'w');
            }
    }

    // Stored roles: a top b with 5 and 6, and the halves 1 and 2.
    static string Stored(params string[] more)
    {
        var file = Write("""<tileset name="x" tilewidth="2" tileheight="2" tilecount="32" columns="2"><image source="art.png" width="4" height="64"/></tileset>""", ".tsx");
        string[] roles = ["top-left", "top", "top-right", "left", "fill", "right", "bottom-left", "bottom", "bottom-right"];
        Cli.Run(["terrain", file, file, "--name", "Dirt", .. roles.SelectMany((r, i) => new[] { "--role", $"{i}={r}" }), "--role", $"{string.Join(",", "5612".Select(Id))}=top"]);
        foreach (var options in more) Cli.Run([options.Split(' ')[0], file, file, .. options.Split(' ')[1..]]);
        return Path.GetFileNameWithoutExtension(file);
    }

    static int Id(char letter) => Letters.IndexOf(letter) - 1;

    static string Ground(string tileset, string top = Top) => MapWith(tileset, ("Art", $"{Dots(90)}/{Dots(90)}/.{top}{Dots(89 - top.Length)}/.d{new string('e', top.Length - 2)}f{Dots(89 - top.Length)}"));

    [Fact]
    public void AStoredTerrainIsMixedAsInTheMap()
    {
        const string paint = "--terrain Dirt --box 30,2,57,2";
        var top = New(Paint(Ground(Stored()), paint));
        Assert.True(top.Count(c => c == 'b') > 25, top);
        Assert.Contains("12", top);
        Assert.DoesNotContain(top.Replace("12", ""), c => c is '1' or '2');
        Assert.Contains("  top, as the map has them: ", output);
        // A probability in the tileset counts more than the map.
        Paint(Ground(Stored($"tile --id {Id('6')} --probability 20")), paint);
        Assert.Contains("  top, by their probability in the tileset: ", output);
        Assert.True(New(Rows(edited, "Art")).Count(c => c == '6') > 30);
    }

    [Fact]
    public void TilesWithoutARoleInTheMapAreNamed()
    {
        // k stands on the ground, and a door is at the bottom of a wall.
        var set = Stored($"terrain --name Dirt --remove {Id('5')} --remove {Id('1')} --remove {Id('2')}");
        var map = MapWith(set, ("Art", $"{Dots(90)}/...k{Dots(86)}/.{Top}{Dots(62)}/.d{new string('e', 25)}f{Dots(62)}"));
        Paint(map, "--terrain Dirt --box 30,2,20,2");
        Assert.Contains($"which weren't used since they have no role: {set}:{Id('5')} x3 as top, {set}:{Id('1')} x1 as top, {set}:{Id('2')} x1 as top. If they are the same terrain, give them roles too", output);
        Paint(Ground(Stored()), "--terrain Dirt --box 30,2,20,2");
        Assert.DoesNotContain("have no role", output);
    }

    [Fact]
    public void DecorateBringsWhatStandsOnTheGround()
    {
        // 34 is two cells wide, and 7 is one.
        foreach (var layer in new[] { "Deco", "Art" })
        {
            var map = Hill(standing: "..7...34....7......34...7..", layer: layer);
            Paint(map, $"{Like} {Right}");
            Assert.Equal(Rows(map, layer).Split('/')[1], Rows(edited, layer).Split('/')[1]);
            Assert.Contains($"on the ground that it was learned from stand {Land}:{Id('7')} x3, {Land}:{Id('3')} x2, {Land}:{Id('4')} x2 on {layer}; --decorate puts such on the new ground too", output);
            Paint(map, $"{Like} {Right} --decorate");
            var row = Rows(edited, layer).Split('/')[1];
            Assert.Equal(Rows(map, layer).Split('/')[1][..29], row[..29]);
            var added = row[30..87];
            Assert.InRange(added.Count(c => c != '.'), 4, 30);
            Assert.DoesNotContain(added.Replace("34", ""), c => c is '3' or '4');
            Assert.Contains($"put on the new ground, on {layer}: ", output);
            // Only new ground gets any.
            var once = Bytes(edited);
            Cli.Run(["paint", edited, edited, .. $"{Like} {Right} --decorate".Split(' ')]);
            Assert.Equal(once, Bytes(edited));
        }
    }

    [Theory]
    // Something higher than a cell, collision, and a tile with a type.
    [InlineData("7", "7", "Deco")]
    [InlineData(".", "X", "Collision2")]
    [InlineData(".", "L", "Deco")]
    public void DecorateLeavesOutWhatIsMoreThanDecoration(string above, string thing, string layer)
    {
        var body = $".{Top}{Dots(33)}/.d{new string('e', 25)}f{Dots(33)}/.d{new string('e', 25)}f{Dots(33)}";
        string Row(string s) => $".....{s}{Dots(55)}";
        var map = Map(("Art", $"{Dots(61)}/{Dots(61)}/{body}"), (layer, $"{Row(above)}/{Row(thing)}/{Dots(61)}/{Dots(61)}/{Dots(61)}"));
        Paint(map, "--like 0,2,29,3 --box 30,2,30,3 --decorate");
        Assert.Equal(Rows(map, layer), Rows(edited, layer));
        Assert.Contains("--decorate: nothing that is one cell high and has no collision or type stands on the ground", output);
    }

    [Fact]
    public void AFlowerOnTheGroundsOwnLayerIsNoTerrain()
    {
        // On a short hill the flower was taken for a part of it, which gave the ground below it a wrong role.
        var map = Map(("Art", $"{Dots(40)}/....7...{Dots(32)}/.ab512b5c{Dots(31)}/.deeeeeef{Dots(31)}"), ("Collision", $"{Dots(40)}/{Dots(40)}/.XXXXXXXX{Dots(31)}/.XXXXXXXX{Dots(31)}"));
        Paint(map, "--like 0,0,10,4 --at 12,1 --draw ....######|##########|##########");
        Assert.DoesNotContain('7', Rows(edited, "Art").Split('/')[1][12..]);
        Assert.Contains("it has no tiles for inner corners", output);
    }

    [Fact]
    public void ATileThatLooksAlikeAtItsSidesGoesAnywhere()
    {
        // The tuft 3 and the stone 4 are only beside the corners. Their sides are like those of the plain top, 1; those of 5 aren't.
        var image = Png(12 * 4, 4, (px, y) => (px / 4, px % 4) is var (tile, x) && tile is 3 or 4 or 5 && (tile == 5 || x is 1 or 2) && y is 1 or 2 ? 0xff0000ffu + ((uint)tile << 12) : 0x808080ff);
        var tileset = Write($"<tileset name=\"t\" tilewidth=\"4\" tileheight=\"4\" tilecount=\"12\" columns=\"12\"><image source=\"{Path.GetFileName(image)}\" width=\"48\" height=\"4\"/></tileset>", ".tsx");
        string Painted(int left, int right)
        {
            string Line(params int[] tiles) => string.Join(",", tiles.Concat(Enumerable.Repeat(0, 50 - tiles.Length)));
            var map = Write($"<map orientation=\"orthogonal\" infinite=\"0\" width=\"50\" height=\"3\" tilewidth=\"4\" tileheight=\"4\" nextlayerid=\"9\"><tileset firstgid=\"1\" source=\"{Path.GetFileName(tileset)}\"/><layer id=\"1\" name=\"Art\" width=\"50\" height=\"3\"><data encoding=\"csv\">\n{Line()},\n{Line(0, 1, left + 1, 2, 2, right + 1, 3)},\n{Line(0, 7, 8, 8, 8, 8, 9)}\n</data></layer></map>");
            Cli.Run("paint", map, edited, "--like", "0,0,8,3", "--box", "10,1,38,2");
            return Csv.CellSpans(Bytes(edited), new TmxMap(edited).Layers[0].Element.First("data")!) is var spans ? string.Join(" ", spans.Skip(50 + 12).Take(34).Select(s => Bytes(edited)[s.Start..s.End])) : "";
        }
        var tiles = Painted(3, 4).Split(' ');
        Assert.InRange(tiles.Count(t => t == "4"), 2, 16);
        Assert.InRange(tiles.Count(t => t == "5"), 2, 16);
        Assert.All(Painted(5, 5).Split(' '), t => Assert.Equal("2", t));
    }
}

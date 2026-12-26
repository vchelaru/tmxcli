using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>tile --shape and --polygon, terrain, and tileset --picture.</summary>
public class TerrainSetTests
{
    const uint Earth = 0x805020ff, Dot = 0xa06030ff, Moss = 0x20a020ff, MutedMoss = 0x606a58ff, MutedEarth = 0x685c50ff;

    /// <summary>
    /// A tileset of tiles 12 wide and 8 high, 4 columns and 3 rows, of earth with a moss edge:
    /// top-left, top, top-right, fill / left, fill with dots, right, inner-bottom-right / slope down over two tiles, empty, lower half.
    /// </summary>
    static string Ground()
    {
        const int w = 12, h = 8;
        var image = Png(4 * w, 3 * h, (x, y) =>
        {
            var (tile, px, py) = (y / h * 4 + x / w, x % w, y % h);
            var (left, top, right) = (px < 2, py < 2, px >= w - 2);
            return tile switch
            {
                0 => left || top ? Moss : Earth,
                1 => top ? Moss : Earth,
                2 => right || top ? Moss : Earth,
                4 => left ? Moss : Earth,
                5 => (px, py) is (5, 3) or (6, 4) ? Dot : Earth,
                6 => right ? Moss : Earth,
                7 => px >= w - 2 && py >= h - 2 ? Moss : Earth,
                8 or 9 => (py + 0.5) / h > (px + 0.5 + (tile - 8) * w) / (2 * w) ? Earth : 0,
                10 => 0,
                11 => py >= h / 2 ? Earth : 0,
                _ => Earth,
            };
        });
        var file = NewSmallPath(".tsx");
        Cli.Run("new-tileset", image, file, "--tile-size", "12,8", "--name", "g");
        return file;
    }

    static (string Text, string Output) Run(string command, string file, params string[] args)
    {
        var output = Cli.Run([command, file, file, .. args]);
        return (Bytes(file), output);
    }

    /// <summary>The lines that are in the second text and not in the first, in order.</summary>
    static string[] Added(string before, string after) => [.. after.Split('\n').Except(before.Split('\n'))];

    [Fact]
    public void ShapesAreWrittenAsTiledDoes()
    {
        var file = Ground();
        var plain = Bytes(file);
        var (text, _) = Run("tile", file, "--box", "1,0,2,1", "--type", "Solid", "--shape", "bottom-half");
        const string shape = "  <objectgroup draworder=\"index\" id=\"2\">\n   <object id=\"1\" x=\"0\" y=\"4\" width=\"12\" height=\"4\"/>\n  </objectgroup>\n </tile>\n";
        Assert.Equal(plain.Replace("</tileset>", $" <tile id=\"1\" type=\"Solid\">\n{shape} <tile id=\"2\" type=\"Solid\">\n{shape}</tileset>"), text);
        Assert.Contains("1 type=Solid shape=bottom-half", Cli.Run("tileset", file));

        // The same again changes nothing, and taking it all away leaves the file as it was.
        Assert.Equal(text, Run("tile", file, "--box", "1,0,2,1", "--shape", "bottom-half").Text);
        Assert.Equal(plain, Run("tile", file, "--box", "1,0,2,1", "--shape", "none", "--type", "").Text);
    }

    [Fact]
    public void ShapeGoesBetweenPropertiesAndAnimation()
    {
        var file = Ground();
        const string tile = " <tile id=\"3\">\n  <properties>\n   <property name=\"a\" value=\"b\"/>\n  </properties>\n  <animation>\n   <frame tileid=\"3\" duration=\"9\"/>\n  </animation>\n </tile>\n";
        File.WriteAllText(file, Bytes(file).Replace("</tileset>", tile + "</tileset>"));
        var before = Bytes(file);
        var (text, _) = Run("tile", file, "--id", "3", "--shape", "full");
        Assert.Equal(before.Replace("  <animation>", "  <objectgroup draworder=\"index\" id=\"2\">\n   <object id=\"1\" x=\"0\" y=\"0\" width=\"12\" height=\"8\"/>\n  </objectgroup>\n  <animation>"), text);
        Assert.Contains("height=\"4\"", Run("tile", file, "--id", "3", "--shape", "top-half").Text);
        Assert.Equal(before, Run("tile", file, "--id", "3", "--shape", "none").Text);
    }

    [Fact]
    public void OnePolygonMakesASlopeOfSeveralTiles()
    {
        var (text, output) = Run("tile", Ground(), "--box", "0,2,3,1", "--polygon", "0,0 24,8 0,8");
        Assert.Contains("8 \"0,0 12,4 12,8 0,8\"\n9 \"0,4 12,8 0,8\"\n10 outside the polygon, no shape", output);
        Assert.Contains("<polygon points=\"0,0 12,4 12,8 0,8\"/>", text);
        Assert.DoesNotContain("id=\"10\"", text);
    }

    [Fact]
    public void ShapesAreSuggestedFromTheArt()
    {
        var file = Ground();
        var (_, output) = Run("tile", file, "--box", "0,0,4,3", "--shape", "auto");
        Assert.Contains("\n5 full (100% of the art)\n", output);
        Assert.Contains("\n8 \"0,0 12,4 12,8 0,8\" (", output);
        Assert.Contains("\n9 \"12,8 0,8 0,4\" (", output);
        Assert.Contains("\n10 empty, left as it was\n11 bottom-half (100% of the art)", output);
    }

    [Fact]
    public void RoundedCornersAreNoSlopesAndClutterGetsNoShape()
    {
        // A 16x16 tile with one corner cut off, and one with two posts.
        var image = Png(32, 16, (x, y) => (x < 16 ? x + y >= 6 : (x - 16) % 12 < 3) ? Earth : 0);
        var file = NewSmallPath(".tsx");
        File.WriteAllText(file, $"<tileset name=\"g\" tilewidth=\"16\" tileheight=\"16\" tilecount=\"2\" columns=\"2\">\n <image source=\"{Path.GetFileName(image)}\" width=\"32\" height=\"16\"/>\n</tileset>\n");
        var (text, output) = Run("tile", file, "--box", "0,0,2,1", "--shape", "auto");
        Assert.Contains("\n0 full CHECK (", output);
        Assert.Contains("\n1 NO SUGGESTION: ", output);
        Assert.DoesNotContain("<tile id=\"1\"", text);
    }

    [Fact]
    public void ShapeThatIsThereAlreadyIsntRewritten()
    {
        var file = Ground();
        File.WriteAllText(file, Bytes(file).Replace("</tileset>", " <tile id=\"3\"><objectgroup><object id=\"9\" x=\"0\" y=\"8\"><polygon points=\"0,0 0,-8 12,-8 12,0\"/></object></objectgroup></tile>\n</tileset>"));
        var before = Bytes(file);
        Assert.Equal(before, Run("tile", file, "--id", "3", "--shape", "full").Text);
    }

    [Fact]
    public void OutlinedSlopesMeetAtTheirTrueHeights()
    {
        // Rises 16 pixels over four tiles, with an outline on top that is up to a pixel higher than the ground.
        var image = Png(64, 16, (x, y) => y >= 15 - x % 16 / 4 - x / 16 * 4 ? Earth : 0);
        var file = NewSmallPath(".tsx");
        File.WriteAllText(file, $"<tileset name=\"g\" tilewidth=\"16\" tileheight=\"16\" tilecount=\"4\" columns=\"4\">\n <image source=\"{Path.GetFileName(image)}\" width=\"64\" height=\"16\"/>\n</tileset>\n");
        var output = Run("tile", file, "--box", "0,0,4,1", "--shape", "auto").Output;
        foreach (var line in new[] { "0 \"16,12 16,16 0,16\"", "1 \"16,8 16,16 0,16 0,12\"", "2 \"16,4 16,16 0,16 0,8\"", "3 \"16,0 16,16 0,16 0,4\"" }) Assert.Contains(line, output);
    }

    [Fact]
    public void EveryRoleSurvivesItsNameAndItsWangId()
    {
        var roles = Enumerable.Range(0, 256).Select(bits => TerrainRole.From(d => (bits >> d & 1) != 0)).Distinct().ToArray();
        Assert.Equal(47, roles.Length);
        Assert.All(roles, r => Assert.Equal(r, TerrainRole.Parse($"{r}")));
        Assert.All(roles, r => Assert.Equal(r, TerrainRole.Of(r.WangId(1), 1)));
        Assert.Equal([0, 0, 1, 1, 1, 0, 0, 0], TerrainRole.Parse("left-top").WangId(1));
        Assert.Equal([1, 1, 1, 0, 1, 1, 1, 1], TerrainRole.Parse("inner-bottom-right").WangId(1));
        Assert.Throws<CliError>(() => TerrainRole.Parse("top+inner-top-left"));
        Assert.Throws<CliError>(() => TerrainRole.Parse("middle"));
    }

    [Fact]
    public void RolesAreSuggestedFromTheArt()
    {
        var file = Ground();
        var plain = Bytes(file);
        var (text, output) = Run("terrain", file, "--name", "Moss", "--box", "0,0,4,2");
        foreach (var line in new[] { "0 top-left", "1 top", "2 top-right", "3 fill", "4 left", "5 fill", "6 right", "7 inner-bottom-right" }) Assert.Contains($"\n{line} ", output);
        Assert.StartsWith(plain.Replace("</tileset>\n", "") + " <wangsets>\n  <wangset name=\"Moss\" type=\"mixed\" tile=\"-1\">\n   <wangcolor name=\"Moss\" color=\"#ff0000\" tile=\"-1\" probability=\"1\"/>\n" +
            "   <wangtile tileid=\"0\" wangid=\"0,0,1,1,1,0,0,0\"/>\n   <wangtile tileid=\"1\" wangid=\"0,0,1,1,1,1,1,0\"/>\n", text);
        Assert.EndsWith("   <wangtile tileid=\"7\" wangid=\"1,1,1,0,1,1,1,1\"/>\n  </wangset>\n </wangsets>\n</tileset>\n", text);

        // Changing one role changes one line, and a role that is set stays when others are suggested.
        var (changed, _) = Run("terrain", file, "--name", "Moss", "--role", "1=left-right");
        Assert.Equal(["   <wangtile tileid=\"1\" wangid=\"1,0,0,0,1,0,0,0\"/>"], Added(text, changed));
        Assert.Equal(changed, Run("terrain", file, "--name", "Moss", "--box", "0,0,4,2").Text);
        Assert.Equal(changed.Replace("   <wangtile tileid=\"1\" wangid=\"1,0,0,0,1,0,0,0\"/>\n", ""), Run("terrain", file, "--name", "Moss", "--remove", "1").Text);
    }

    [Fact]
    public void RolesAreSuggestedFromAMap()
    {
        // All four tiles look the same, so only the map can tell. The hill is 3 wide with its left side at x 1 and its top at y 1.
        var set = NewSmallPath(".tsx");
        Cli.Run("new-tileset", Png(8, 2, (_, _) => Earth), set, "--tile-size", "2,2");
        var map = NewSmallPath();
        Cli.Run("new-map", map, "--size", "8,6", "--tileset", set, "--layer", "A");
        void Paint(string box, string tile) => Cli.Run("set", map, map, "--layer", "A", "--box", box, "--tile", $"{Path.GetFileNameWithoutExtension(set)}:{tile}");
        Paint("1,1,6,1", "0"); Paint("1,2,1,4", "1"); Paint("2,2,4,4", "2"); Paint("6,2,1,4", "3");
        var (_, output) = Run("terrain", set, "--name", "Hill", "--box", "0,0,4,1", "--from", map);
        Assert.Contains("\n1 left (4 uses in ", output);
        Assert.Contains("\n2 fill (16 uses in ", output);
        Assert.Contains("\n3 right (4 uses in ", output);
        Assert.Contains("\n0 top (6 uses in ", output);
    }

    [Fact]
    public void SlopesGoInASetOfTheirOwn()
    {
        var file = Ground();
        Assert.Contains("no sloped collision shape", Assert.Throws<CliError>(() => Run("terrain", file, "--name", "Moss", "--role", "8=slope")).Message);
        Run("tile", file, "--box", "0,2,2,1", "--shape", "auto");
        var (text, output) = Run("terrain", file, "--name", "Moss", "--box", "0,2,2,1", "--role", "5=fill", "--role", "4=under:8,9");
        Assert.Contains("\n8 slope (its collision shape is one)", output);
        Assert.Contains("\n4 under 8,9", output);
        Assert.Contains("  <wangset name=\"Moss slopes\" type=\"mixed\" tile=\"-1\">\n   <wangcolor name=\"Moss\" color=\"#ff0000\" tile=\"-1\" probability=\"1\"/>\n" +
            "   <wangcolor name=\"under 8\" color=\"#0000ff\" tile=\"-1\" probability=\"1\"/>\n" +
            "   <wangtile tileid=\"4\" wangid=\"2,1,1,1,1,1,1,1\"/>\n   <wangtile tileid=\"8\" wangid=\"0,0,0,1,2,1,1,1\"/>\n   <wangtile tileid=\"9\" wangid=\"0,0,0,0,2,1,0,0\"/>\n  </wangset>\n", text);
        Assert.Contains("8 shape=\"0,0 12,4 12,8 0,8\" Moss=slope", Cli.Run("tileset", file));
        Assert.Contains("\n4 Moss=under:8,9", Cli.Run("tileset", file));

        // Slopes that get different tiles are kept apart, and the output says what that changes.
        (text, output) = Run("terrain", file, "--name", "Moss", "--role", "0=under:8");
        Assert.Contains("\n0 under 8\n4 is no longer under 8, which has other tiles now", output);
        Assert.Contains("\n4 Moss=under:9\n", Cli.Run("tileset", file) + "\n");
        Assert.Contains("name=\"under 8\"", text);
        Assert.Contains("name=\"under 9\"", text);
        Assert.Contains("the slopes 8,9 have different tiles under them already, 0 and 4", Assert.Throws<CliError>(() => Run("terrain", file, "--name", "Moss", "--role", "1=under:8,9")).Message);
        Assert.Contains("\n4 under 8,9", Run("terrain", file, "--name", "Moss", "--remove", "0", "--role", "4=under:8,9").Output);

        // A tile never comes under another slope unless it was asked for.
        Assert.Contains("tile 4 would be under 9 too", Assert.Throws<CliError>(() => Run("terrain", file, "--name", "Moss", "--role", "4=under:8", "--role", "0=under:8,9")).Message);
        Run("terrain", file, "--name", "Moss", "--role", "4=under:8");
        Assert.Contains("tile 4 would be under 9 too", Assert.Throws<CliError>(() => Run("terrain", file, "--name", "Moss", "--role", "0=under:8,9")).Message);
        Run("terrain", file, "--name", "Moss", "--role", "0=under:9");
        Assert.Contains("too, since slopes that share a tile share all of them", Assert.Throws<CliError>(() => Run("terrain", file, "--name", "Moss", "--role", "0=under:8,9")).Message);
        // Two tiles for one slope both go there, and neither is said to be gone.
        output = Run("terrain", file, "--name", "Moss", "--remove", "0", "--role", "4,5=under:8").Output;
        Assert.Contains("\n4 under 8\n5 under 8", output);
        Assert.DoesNotContain("no longer", output);
        Run("terrain", file, "--name", "Moss", "--remove", "5", "--role", "4=under:8,9");

        // A slope that gets another role has no tiles below it any more.
        Assert.Contains("\n4 is no longer under 8, which isn't a slope any more", Run("terrain", file, "--name", "Moss", "--role", "8=top").Output);

        // A tile is in one of the two sets only.
        Assert.Single(Run("terrain", file, "--name", "Moss", "--role", "4=left").Text.Split('\n'), l => l.Contains("tileid=\"4\""));
    }

    /// <summary>Tiles of 16x16: a slope up of moss on earth and the tile under it, the same down, earth, earth with moss at the top, and tile 1 with moss at its far side and at its bottom.</summary>
    /// <param name="scale">How many times 16 pixels a tile is.</param>
    /// <param name="band">How deep the moss is, in pixels.</param>
    /// <param name="hasTwo">Whether 5 looks as 1 does, and 3 is a pixel off.</param>
    static string Hills(int scale = 1, int band = 8, uint moss = Moss, uint earth = Earth, bool hasTwo = false)
    {
        var size = 16 * scale;
        var file = NewSmallPath(".tsx");
        Cli.Run("new-tileset", Png(8 * size, size, (px, y) =>
        {
            var (tile, x) = (px / size, px % size);
            if (hasTwo && tile == 5) tile = 1;
            if (hasTwo && (tile, x, y) == (3, 0, 0)) return 0x3040f0ff;
            var deep = tile switch { 0 => x + y - size + 1, 1 or 6 or 7 => x + y + 1, 2 => y - x, 3 => y + size - x, 5 => y, _ => 99 };
            return deep < 0 ? 0 : deep < band || (tile == 6 && x > size - 4) || (tile == 7 && y > size - 4) ? moss : earth;
        }), file, "--tile-size", $"{size},{size}", "--name", "h");
        Run("tile", file, "--id", "0", "--polygon", $"0,{size} {size},0 {size},{size}");
        Run("tile", file, "--id", "2", "--polygon", $"0,0 {size},{size} 0,{size}");
        return file;
    }

    [Fact]
    public void FindsTheTilesUnderSlopesByTheirEdges()
    {
        var file = Hills();
        var found = Run("terrain", file, "--name", "Moss", "--box", "0,0,7,1", "--fill", "4").Output;
        Assert.Contains("\n1 under 0 (their edges go on in it)", found);
        Assert.Contains("\n3 under 2 (their edges go on in it)", found);
        Assert.DoesNotContain("under:", found);

        // Wrong ones are named, and found again.
        Run("terrain", file, "--name", "Moss", "--remove", "1", "--role", "3=under:0");
        Assert.Contains("these don't fit the art of the slope above them: 3 under 0. --find-under", Cli.Run("terrain", file));
        Assert.Contains("no tile yet for: under:2, whose art looks cut off", Cli.Run("terrain", file));
        found = Run("terrain", file, "--name", "Moss", "--find-under").Output;
        Assert.Contains("\n1 under 0 ", found);
        Assert.Contains("\n3 under 2 ", found);
        Assert.DoesNotContain("don't fit", found);
        // One whose far side or bottom isn't plain doesn't fit, since plain ground is there.
        var other = Hills();
        Assert.DoesNotContain("under 0", Run("terrain", other, "--name", "Moss", "--id", "0", "--id", "6", "--id", "7", "--id", "4", "--fill", "4").Output);
        // What was given by hand stays.
        Assert.Contains("\n6 under 0\n", Run("terrain", file, "--name", "Moss", "--find-under", "--role", "6=under:0").Output);
        Assert.Contains("  under 0: 1,6", Cli.Run("terrain", file));
        Assert.Contains("has no slopes yet", Assert.Throws<CliError>(() => Run("terrain", file, "--name", "Sand", "--find-under")).Message);
    }

    [Theory]
    [InlineData(1, 3, Moss, Earth)]
    [InlineData(1, 4, Moss, Earth)]
    [InlineData(2, 5, Moss, Earth)]
    [InlineData(2, 11, Moss, Earth)]
    // Muted colors, not far from each other.
    [InlineData(1, 8, MutedMoss, MutedEarth)]
    [InlineData(1, 3, MutedMoss, MutedEarth)]
    public void FindsTheTilesUnderSlopesWhateverTheArt(int scale, int band, uint moss, uint earth)
    {
        var file = Hills(scale, band, moss, earth);
        var found = Run("terrain", file, "--name", "Moss", "--box", "0,0,7,1", "--fill", "4").Output;
        Assert.Contains("\n1 under 0 (their edges go on in it)", found);
        Assert.Contains("\n3 under 2 (their edges go on in it)", found);
        // What is right stays, and what isn't is replaced.
        var before = Bytes(file);
        found = Run("terrain", file, "--name", "Moss", "--find-under").Output;
        Assert.Contains("\n1 kept under 0, since no other tile fits better", found);
        Assert.DoesNotContain("removed", found);
        Assert.Equal(before, Bytes(file));
        Run("terrain", file, "--name", "Moss", "--remove", "1", "--remove", "3", "--role", "7=under:0");
        Assert.Contains("no tile yet for: under:2", Cli.Run("terrain", file));
        found = Run("terrain", file, "--name", "Moss", "--find-under").Output;
        Assert.Contains("\n1 under 0 ", found);
        Assert.Contains("\n7 removed, was under 0", found);
        // The same when the right one is there too.
        Run("terrain", file, "--name", "Moss", "--role", "7=under:0");
        Assert.Contains("\n7 removed, was under 0", Run("terrain", file, "--name", "Moss", "--find-under").Output);
        Assert.Contains("  under 0: 1\n", Cli.Run("terrain", file));
    }

    [Fact]
    public void ATileThatWasSetByHandStaysWhenNoneFitsBetter()
    {
        // All of the image but the tile that fits is taken by roles.
        var file = Hills();
        Run("terrain", file, "--name", "Moss", "--role", "0=slope", "--role", "4=fill", "--role", "7=under:0", "--role", "1=top", "--role", "3=left", "--role", "5=right", "--role", "6=bottom");
        var found = Run("terrain", file, "--name", "Moss", "--find-under").Output;
        Assert.Contains("\n7 kept under 0, since no other tile fits better", found);
        Assert.Contains("  under 0: 7", Cli.Run("terrain", file));
        // A slope with no band, whose art the plain inside goes on with.
        file = Hills(band: 0);
        Run("terrain", file, "--name", "Moss", "--role", "0=slope", "--role", "4=fill", "--role", "7=under:0");
        Assert.Contains("\n7 removed, was under 0, where the plain inside fits better", Run("terrain", file, "--name", "Moss", "--find-under").Output);
    }

    [Fact]
    public void FindsAMirroredTileUnderASlopeWhereNoPlainOneFits()
    {
        var file = Hills();
        // Without 3, which is 1 mirrored.
        var (text, found) = Run("terrain", file, "--name", "Moss", "--id", "0", "--id", "1", "--id", "2", "--id", "4", "--fill", "4");
        Assert.Contains("\n1 under 0 (their edges go on in it)\n1/H under 2 (their edges go on in it)\n", found);
        Assert.Contains(" <transformations hflip=\"1\" vflip=\"0\" rotate=\"0\" preferuntransformed=\"1\"/>\n <image ", text);
        Assert.Contains("mirrored tiles are allowed in this tileset now", found);
        Assert.DoesNotContain("don't fit", Cli.Run("terrain", file));
        // It stays, although 3 fits as well.
        found = Run("terrain", file, "--name", "Moss", "--find-under").Output;
        Assert.Contains("\n1 kept under 0; 1/H kept under 2, since no other tile fits better", found);
        Assert.Equal(text, Bytes(file));
        // All that look alike go the same way.
        file = Hills(hasTwo: true);
        found = Run("terrain", file, "--name", "Moss", "--id", "0", "--id", "1", "--id", "2", "--id", "5", "--id", "4", "--fill", "4").Output;
        foreach (var under in new[] { "1 under 0", "5 under 0", "1/H under 2", "5/H under 2" }) Assert.Contains($"\n{under} ", found);
        // A plain tile goes first, unless a mirrored one is clearly better.
        file = Hills(hasTwo: true);
        Assert.DoesNotContain("<transformations", Run("terrain", file, "--name", "Moss", "--box", "0,0,5,1", "--fill", "4").Text);
        file = Hills();
        Assert.DoesNotContain("<transformations", Run("terrain", file, "--name", "Moss", "--box", "0,0,7,1", "--fill", "4").Text);
    }

    [Fact]
    public void ACornerThatIsCutOffHasTheTerrainsSideBelowIt()
    {
        var file = NewSmallPath(".tsx");
        // 0 starts halfway up its side, with moss down that side. 1 is plain, 2 has moss along its top and 3 is a slope that leads to 0.
        Cli.Run("new-tileset", Png(4 * 16, 16, (px, y) =>
        {
            var (tile, x) = (px / 16, px % 16);
            return tile == 0 && y < 8 - x / 2 || tile == 3 && y < 16 - x / 2 ? 0 : tile == 0 && x < 5 || tile == 2 && y < 5 && x < 5 ? Moss : Earth;
        }), file, "--tile-size", "16,16", "--name", "c");
        Run("tile", file, "--id", "0", "--polygon", "0,8 16,0 16,16 0,16");
        Run("terrain", file, "--name", "Moss", "--role", "0=slope", "--role", "1=fill");
        Assert.DoesNotContain("under", Cli.Run("terrain", file));
        Assert.DoesNotContain("under 0", Run("terrain", file, "--name", "Moss", "--find-under").Output);
        Run("tile", file, "--id", "3", "--polygon", "0,16 16,8 16,16");
        Run("terrain", file, "--name", "Moss", "--role", "3=slope");
        Assert.Contains("\n2 under 0 ", Run("terrain", file, "--name", "Moss", "--find-under").Output);
    }

    [Fact]
    public void ASlopeWithoutAPlainShapeIsNamed()
    {
        var file = Hills();
        Run("terrain", file, "--name", "Moss", "--box", "0,0,7,1", "--fill", "4");
        Run("tile", file, "--id", "0", "--shape", "none");
        Assert.Contains("one plain collision shape, which these don't have: 0.", Assert.Throws<CliError>(() => Run("terrain", file, "--name", "Moss", "--find-under")).Message);
        Assert.Contains("3 kept under 2", Run("terrain", file, "--name", "Moss", "--find-under", "--remove", "0").Output);
    }

    [Fact]
    public void CountsTheTilesUnderSlopesThatAreNotSure()
    {
        // 1 goes on below the slope only in its top row.
        var file = NewSmallPath(".tsx");
        Cli.Run("new-tileset", Png(3 * 16, 16, (px, y) =>
        {
            var (tile, x) = (px / 16, px % 16);
            return tile == 0 && x + y < 15 ? 0 : tile == 0 && x + y < 23 || tile == 1 && y < 1 && x + y < 5 ? Moss : Earth;
        }), file, "--tile-size", "16,16", "--name", "u");
        Run("tile", file, "--id", "0", "--polygon", "0,16 16,0 16,16");
        var found = Run("terrain", file, "--name", "Moss", "--box", "0,0,3,1", "--fill", "2").Output;
        Assert.Contains("\n1 under 0 CHECK (", found);
        Assert.Contains($" {found.Split('\n').Count(l => l.Contains(" CHECK ("))} marked CHECK", found);
    }

    [Fact]
    public void ListsTheTerrainsOfATileset()
    {
        var file = Hills();
        Assert.Equal("no terrains", Cli.Run("terrain", file));
        Run("terrain", file, "--name", "Moss", "--role", "4=fill", "--role", "5=top", "--role", "0=slope");
        Assert.StartsWith("Moss: 2 tiles, 1 slope tiles\n  fill: 4\n  top: 5\n  slope: 0\nno tile yet for: ", Cli.Run("terrain", file));
        Assert.Contains("no terrain named Sand. Terrains: Moss", Assert.Throws<CliError>(() => Cli.Run("terrain", file, "--name", "Sand")).Message);
        Assert.Contains("--role changes the tileset; give the path", Assert.Throws<CliError>(() => Cli.Run("terrain", file, "--name", "Moss", "--role", "1=left")).Message);
    }

    [Fact]
    public void NamesASlopeWhoseShapeIsAFewPixelsOff()
    {
        var file = Hills();
        Run("terrain", file, "--name", "Moss", "--box", "0,0,7,1", "--fill", "4");
        Assert.DoesNotContain("pixels off", Cli.Run("tileset", file));
        Run("tile", file, "--id", "0", "--polygon", "0,14 16,0 16,16 0,16");
        const string off = "0 is 2 pixels off at its left side: its surface is at y 14, and what it could join is at 16\n  correct it with: tmxcli tile ";
        var said = Cli.Run("tileset", file);
        Assert.Contains($"\nslope {off}", said);
        Assert.EndsWith($" --id 0 --polygon \"0,16 16,0 16,16\"", said);
        Assert.EndsWith($" --id 0 --polygon \"0,16 16,0 16,16\"", Cli.Run("tileset", file, "--id", "0"));
        Assert.DoesNotContain("pixels off", Cli.Run("tileset", file, "--id", "2"));
        var map = NewSmallPath();
        Cli.Run("new-map", map, "--size", "6,4", "--tileset", file, "--layer", "A");
        Assert.Contains($":{off}", Assert.Throws<CliError>(() => Cli.Run("paint", map, NewSmallPath(), "--terrain", "Moss", "--at", "1,2", "--draw", "/##|###")).Message);
        // What it says can be run, and corrects it. A slope that is off at both sides gets one command for both.
        Run("tile", file, "--id", "0", "--polygon", "0,14 16,1 16,16 0,16");
        said = Cli.Run("terrain", file);
        Cli.Run([.. Text.SplitWords(Assert.Single(said.Split('\n'), l => l.Contains("correct it with")).Split(": tmxcli ")[1])]);
        Assert.DoesNotContain("pixels off", Cli.Run("tileset", file));
        Assert.Contains("shape=\"0,16 16,0 16,16\"", Cli.Run("tileset", file, "--id", "0"));
        // Of two that don't meet each other only one moves.
        Run("tile", file, "--id", "0", "--polygon", "0,16 16,8 16,16");
        Run("tile", file, "--id", "5", "--polygon", "0,9 16,0 16,16 0,16");
        Assert.Single(Cli.Run("tileset", file).Split('\n'), l => l.Contains("correct it with"));
    }

    [Fact]
    public void SetsMadeInTiledWithOtherRulesAreLeftAlone()
    {
        var file = Ground();
        File.WriteAllText(file, Bytes(file).Replace("</tileset>", " <wangsets>\n  <wangset name=\"Roads\" type=\"corner\" tile=\"-1\">\n   <wangcolor name=\"a\" color=\"#ff0000\" tile=\"-1\" probability=\"1\"/>\n   <wangtile tileid=\"1\" wangid=\"0,1,0,1,0,0,0,0\"/>\n  </wangset>\n </wangsets>\n</tileset>"));
        Assert.Contains("the type corner", Assert.Throws<CliError>(() => Run("terrain", file, "--name", "Roads", "--role", "2=top")).Message);
        Assert.Contains("\n1 Roads=[0,1,0,1,0,0,0,0]", Cli.Run("tileset", file));
        var before = Bytes(file);
        var (text, _) = Run("terrain", file, "--name", "Moss", "--role", "2=top");
        Assert.Equal(before, text.Remove(text.IndexOf("  <wangset name=\"Moss\"", StringComparison.Ordinal), text.IndexOf(" </wangsets>", StringComparison.Ordinal) - text.IndexOf("  <wangset name=\"Moss\"", StringComparison.Ordinal)));
    }

    [Fact]
    public void PictureShowsShapesAndRoles()
    {
        var file = Ground();
        Run("tile", file, "--id", "5", "--id", "3", "--type", "Solid", "--shape", "bottom-half");
        Run("terrain", file, "--name", "Moss", "--role", "5=top");
        var png = NewSmallPath(".png");
        Assert.EndsWith("tiles 1,1,1,1", Cli.Run("tileset", file, "--picture", png, "--box", "1,1,1,1"));
        var picture = ReadPng(png);
        int Count(params byte[] color) => picture.Data.Chunk(4).Count(p => p.SequenceEqual(color));
        // Tiles are 96x64 here: the open side is a band of 5 pixels, and the shape's red goes over the lower half only.
        Assert.InRange(Count(255, 230, 0, 255), 96 * 5 - 50, 96 * 5);
        Assert.True(Count(255, 0, 0, 255) > 200);
        Assert.InRange(Count(0x80, 0x50, 0x20, 255), 96 * 32 * 6 / 10, 96 * 32);
        // Only the outline of the shape, 2 pixels wide, and the key's square of 18x16 are red, and the art stays as it is inside. The id and the open side are beside the tile.
        Cli.Run("tileset", file, "--picture", png, "--box", "1,1,1,1", "--outline");
        picture = ReadPng(png);
        Assert.InRange(Count(0x80, 0x50, 0x20, 255), 96 * 64 * 8 / 10, 96 * 64);
        Assert.Equal(2 * 96 * 2 + 2 * 28 * 2 + 18 * 16, Count(255, 0, 0, 255));
        Assert.Contains("--outline is for --picture", Assert.Throws<CliError>(() => Cli.Run("tileset", file, "--outline")).Message);
        file = Ground();
        Run("terrain", file, "--name", "Moss", "--role", "3=top-left");
        Cli.Run("tileset", file, "--picture", png, "--box", "3,0,1,1");
        picture = ReadPng(png);
        Assert.Equal(96 * 64, Count(0x80, 0x50, 0x20, 255));
        Assert.Contains("show at most", Assert.Throws<CliError>(() => Cli.Run("tileset", SampleTilesets.Single(f => f.EndsWith("StandardTileset.tsx", StringComparison.Ordinal)), "--picture", png)).Message);
    }

    [Fact]
    public void PictureShowsEachSlopeOnTheTileUnderIt()
    {
        // 1 is under 0, and mirrored under 2. Both are black at the top, so black is seen only there and in the tiles themselves.
        var file = Hills(moss: 0x010203ff);
        Run("terrain", file, "--name", "Moss", "--id", "0", "--id", "1", "--id", "2", "--id", "4", "--fill", "4");
        var png = NewSmallPath(".png");
        Cli.Run("tileset", file, "--picture", png, "--box", "0,0,3,1");
        var picture = ReadPng(png);
        bool IsMoss(int x, int y) => picture.Data.AsSpan((y * picture.Width + x) * 4, 4).SequenceEqual(new byte[] { 1, 2, 3, 255 });
        // Along the side where a slope is low, its moss goes on 8 pixels into the tile below, which are 32 here.
        var bottom = Enumerable.Range(0, picture.Height).Last(y => Enumerable.Range(0, picture.Width).Any(x => IsMoss(x, y)));
        int[] at = [.. Enumerable.Range(0, picture.Width).Where(x => IsMoss(x, bottom))];
        Assert.Equal([12, 13, 14, 15, 150, 151, 152, 153], at);
    }
}

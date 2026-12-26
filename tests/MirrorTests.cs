using System.Text.RegularExpressions;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>Terrains whose tiles are used mirrored too, as the tileset's transformations allow.</summary>
public class MirrorTests : LetterMaps
{
    static int Id(char letter) => Letters.IndexOf(letter) - 1;

    /// <summary>A terrain with the given roles by letter. w is a slope up in one cell, y and z are one over two cells.</summary>
    static string Tileset(string roles, params string[] more)
    {
        var file = Write("""<tileset name="x" tilewidth="2" tileheight="2" tilecount="32" columns="2"><image source="art.png" width="4" height="64"/></tileset>""", ".tsx");
        foreach (var (tile, polygon) in new[] { ('w', "0,2 2,0 2,2"), ('x', "0,0 2,2 0,2"), ('y', "0,2 2,1 2,2"), ('z', "0,1 2,0 2,2 0,2") })
            Cli.Run("tile", file, file, "--id", $"{Id(tile)}", "--polygon", polygon);
        foreach (var line in more.Prepend(roles)) Terrain(file, line);
        return Path.GetFileNameWithoutExtension(file);
    }

    static string FileOf(string set) => Path.Combine(Path.GetDirectoryName(NewSmallPath())!, set + ".tsx");

    /// <summary>Roles such as "a=top-left w=slope 2/H=under:w".</summary>
    static string Terrain(string file, string roles) => Cli.Run(["terrain", file, file, "--name", "Dirt", .. roles.Split(' ').SelectMany(r => new[] { "--role", ToIds(r) })]);

    static string ToIds(string role)
    {
        var parts = role.Split('=', ':');
        parts[0] = $"{Id(parts[0][0])}{parts[0][1..]}";
        return parts.Length == 2 ? $"{parts[0]}={parts[1]}" : $"{parts[0]}=under:{string.Join(",", parts[2].Split(',').Select(s => Id(s[0])))}";
    }

    /// <summary>The cells as letters, with H and V behind mirrored ones.</summary>
    string Paint(string map, string options)
    {
        Edit("paint", map, options);
        return string.Join("/", Regex.Match(Bytes(edited), "<data[^>]*>\n([^<]*)\n<").Groups[1].Value.Split('\n').Select(r => string.Concat(r.TrimEnd(',').Split(',').Select(uint.Parse)
            .Select(g => $"{Letters[(int)(g & 0x1fffffff)]}{(g >> 31 == 1 ? "H" : "")}{((g >> 30 & 1) == 1 ? "V" : "")}"))));
    }

    static string Empty(int width, int height) => string.Join("/", Enumerable.Repeat(new string('.', width), height));

    const string Allowed = "<transformations hflip=\"1\" vflip=\"0\" rotate=\"0\" preferuntransformed=\"1\"/>";

    [Fact]
    public void AMirroredTileHasTheMirroredRoleWhereNoPlainOneHasIt()
    {
        var set = Tileset("a=top-left b=top d=left e=fill f=right");
        Assert.Contains("no tile for these cells", Error("paint", MapWith(set, ("Art", Empty(5, 5))), "--terrain Dirt --box 1,1,3,3"));
        var said = Terrain(FileOf(set), "a/H=top-right b/V=bottom");
        Assert.Contains($"\n{Id('a')}/H top-right, since {Id('a')} is top-left\n{Id('b')}/V bottom, since {Id('b')} is top\n", said);
        Assert.Contains("mirrored tiles are allowed in this tileset now", said);
        Assert.DoesNotContain(" bottom-left", said);
        Assert.Contains("<transformations hflip=\"1\" vflip=\"1\" rotate=\"0\" preferuntransformed=\"1\"/>", Bytes(FileOf(set)));
        // f is right itself, so d isn't used for it.
        Assert.Equal("...../.abaH./.def./.aVbVaHV./.....", Paint(MapWith(set, ("Art", Empty(5, 5))), "--terrain Dirt --box 1,1,3,3"));
        Assert.Contains("mirrored", output);
        var once = Bytes(edited);
        Cli.Run("paint", edited, edited, "--terrain", "Dirt", "--box", "1,1,3,3");
        Assert.Equal(once, Bytes(edited));
        Assert.DoesNotContain("are allowed in this tileset now", Terrain(FileOf(set), "a/H=top-right"));
    }

    [Fact]
    public void AMirroredTileGetsNoOtherRoleThanTheMirroredOne()
    {
        var set = Tileset("a=top-left b=top e=fill");
        Assert.Contains($"tile {Id('a')}/H can't be left, since {Id('a')} is top-left. In Tiled a mirrored tile has the mirrored role of the plain one, so {Id('a')} would have to be right", Assert.Throws<CliError>(() => Terrain(FileOf(set), "a/H=left")).Message);
        // One without a role gets what makes the mirrored one so.
        Assert.Contains($"\n{Id('d')}/H right, since {Id('d')} is left", Terrain(FileOf(set), "d/H=right"));
        Assert.Contains("a mirrored tile is written 0/H, 0/V or 0/HV: 0/X", Assert.Throws<CliError>(() => Terrain(FileOf(set), "a/X=left")).Message);
    }

    [Theory]
    [InlineData("a/H=top-right", "a=left")]
    [InlineData("a/H=top-right", "a/V=top-left")]
    [InlineData("e=fill", "e/H=under:w")]
    [InlineData("w=slope", "w/H=left")]
    [InlineData("2=under:w", "2/H=under:w,x")]
    public void ATileAndItsMirroredFormAreNotGivenRolesThatDoNotAgree(string one, string other)
    {
        var set = Tileset("w=slope x=slope b=top");
        var was = Bytes(FileOf(set));
        foreach (var roles in new[] { $"{one} {other}", $"{other} {one}", $"{one} b=top {other}" })
            Assert.Contains("is given two roles, ", Assert.Throws<CliError>(() => Terrain(FileOf(set), roles)).Message);
        Assert.Contains($"tile {Id('a')} is given two roles, {Id('a')}/H=top-right and --remove {Id('a')}. ", Assert.Throws<CliError>(() => Cli.Run("terrain", FileOf(set), FileOf(set), "--name", "Dirt", "--role", ToIds("a/H=top-right"), "--remove", $"{Id('a')}")).Message);
        Assert.Equal(was, Bytes(FileOf(set)));
        // Those that agree are fine.
        Assert.Contains($"\n{Id('a')}/H top-right, since {Id('a')} is top-left\n", Terrain(FileOf(set), "a/H=top-right a=top-left a/V=bottom-left"));
        Assert.Contains($"\n{Id('w')}/H slope", Terrain(FileOf(set), "w/H=slope w=slope"));
    }

    [Fact]
    public void ATileCanBeUnderASlopeMirrored()
    {
        var set = Tileset("a=top-left b=top c=top-right d=left e=fill f=right w=slope x=slope 2=under:w 2/H=under:x");
        Assert.Contains(Allowed, Bytes(FileOf(set)));
        Assert.Contains($"\n{Id('2')} Dirt=under:{Id('w')} Dirt/H=under:{Id('x')}", Cli.Run("tileset", FileOf(set)));
        Assert.Contains($"  under {Id('w')}, /H under {Id('x')}: {Id('2')}", Cli.Run("terrain", FileOf(set)));
        const string hill = "--terrain Dirt --at 1,1 --draw ./#\\.|/###\\";
        var map = MapWith(set, ("Art", "......./......./......./bbbbbbb/eeeeeee"));
        Assert.Equal("......./..wbx../.w2e2Hx./b2eee2Hb/eeeeeee", Paint(map, hill));
        var once = Bytes(edited);
        Cli.Run("paint", edited, edited, "--terrain", "Dirt", "--at", "1,1", "--draw", "./#\\.|/###\\");
        Assert.Equal(once, Bytes(edited));
    }

    [Theory]
    // In any order, and in one command or several.
    [InlineData("2/H=under:x", "2=under:w")]
    [InlineData("2=under:w", "2/H=under:x")]
    [InlineData("2/H=under:x 2=under:w")]
    [InlineData("2=under:w 3=under:w", "2/H=under:x 3/H=under:x")]
    [InlineData("2=under:x", "2=under:w", "2/H=under:x")]
    public void TheOrderOfMirroredTilesDoesNotMatter(params string[] lines)
    {
        var set = Tileset("w=slope x=slope e=fill b=top", lines);
        Assert.Contains($"\n{Id('2')} Dirt=under:{Id('w')} Dirt/H=under:{Id('x')}", Cli.Run("tileset", FileOf(set)));
        if (lines[0].Contains('3')) Assert.Contains($"\n{Id('3')} Dirt=under:{Id('w')} Dirt/H=under:{Id('x')}", Cli.Run("tileset", FileOf(set)));
    }

    [Fact]
    public void AllowingMirroredTilesLeavesOtherSlopesAsTheyWere()
    {
        // 2 is under slopes that go both ways, not mirrored.
        var set = Tileset("w=slope x=slope y=slope z=slope e=fill b=top 2=under:w,x 3/H=under:y");
        Assert.Contains($"\n{Id('2')} Dirt=under:{Id('w')},{Id('x')}\n", Cli.Run("tileset", FileOf(set)) + "\n");
        Assert.Contains($"\n{Id('3')} Dirt/H=under:{Id('y')}\n", Cli.Run("tileset", FileOf(set)) + "\n");
        // Slopes share all their tiles.
        Assert.Contains("slopes that share a tile share all of them", Assert.Throws<CliError>(() => Terrain(FileOf(set), "2/H=under:y")).Message);
        Assert.Contains("slopes that share a tile share all of them", Assert.Throws<CliError>(() => Terrain(FileOf(set), "4/H=under:w")).Message);
        // Upside down.
        Assert.Contains($"\n{Id('4')}/V under {Id('z')}\n", Terrain(FileOf(set), "4/V=under:z"));
        Assert.Contains($"\n{Id('4')} Dirt/V=under:{Id('z')}\n", Cli.Run("tileset", FileOf(set)) + "\n");
        Assert.Contains($"  slope: {string.Join(",", "wxyz".Select(Id))}\n", Cli.Run("terrain", FileOf(set)));
    }

    [Fact]
    public void AMirroredTileCanBeTakenFromASlope()
    {
        var set = Tileset("w=slope x=slope z=slope e=fill b=top");
        string Slope(char slope) => Regex.Match(Bytes(FileOf(set)), $"tileid=\"{Id(slope)}\"[^>]*").Value;
        var alone = Slope('z');
        Terrain(FileOf(set), "2=under:w 2/H=under:x,z");
        Assert.NotEqual(alone, Slope('z'));
        // Another tile has to go the same way under each of them.
        Assert.Contains("are mirrored in another way", Assert.Throws<CliError>(() => Terrain(FileOf(set), "3=under:w,x,z")).Message);
        Terrain(FileOf(set), "2/H=under:x");
        Assert.Equal(alone, Slope('z'));
        Assert.Contains($"\n{Id('2')} Dirt=under:{Id('w')} Dirt/H=under:{Id('x')}\n", Cli.Run("tileset", FileOf(set)) + "\n");
    }

    [Fact]
    public void ASlopeCanBeMirrored()
    {
        // There is no slope down, and x isn't one of the terrain's.
        var set = Tileset("a=top-left b=top e=fill w=slope 2=under:w");
        var map = MapWith(set, ("Art", "...../...../bbbbb/eeeee"));
        Assert.Contains("It has none that go down to the right at all", Error("paint", map, "--terrain Dirt --at 1,1 --draw /#\\"));
        Assert.Contains($"\n{Id('w')}/H slope, since {Id('w')} is slope", Terrain(FileOf(set), "w/H=slope"));
        Assert.Equal("...../.wbwH./b2e2Hb/eeeee", Paint(map, "--terrain Dirt --at 1,1 --draw /#\\"));
    }

    /// <summary>A block at 12,1 of two rows, with tiles upside down in the lower one, which has the ground around it below it.</summary>
    static void AddMirrored(string map, bool isSolid, string top = "pp", string bottom = "ab")
    {
        for (var i = 0; i < 2; i++)
        {
            Cli.Run("set", map, map, "--layer", "Art", "--at", $"{12 + i},1", "--tile", $"{Land}:{Id(top[i])}");
            Cli.Run("set", map, map, "--layer", "Art", "--at", $"{12 + i},2", "--tile", $"{Land}:{Id(bottom[i])}", "--flip", "V");
        }
        if (isSolid) Cli.Run("set", map, map, "--layer", "Coll", "--box", "12,1,2,2", "--tile", $"{Land}:{Id('X')}");
    }

    /// <summary>Lets the tiles of a map be mirrored, in a tileset of its own.</summary>
    static string Allow(string map, string flips)
    {
        var tileset = Write(Bytes(FileOf(Land)).Replace("columns=\"2\">", $"columns=\"2\"><transformations {flips}/>"), ".tsx");
        return Write(Bytes(map).Replace(Land, Path.GetFileNameWithoutExtension(tileset)));
    }

    [Fact]
    public void AMissingBottomEdgeIsTheTopEdgeMirroredWhereTheMapDoesThat()
    {
        // The hill goes on past the end of the map, so it shows no bottom edge.
        const string overhang = "--like 0,0,6,4 --layer Art --at 7,0 --draw ####|####|..##|..##";
        var map = Map(("Art", "............../.abbc........./.deef........./.deef........."), ("Coll", "............../.XXXX........./.XXXX........./.XXXX........."));
        Assert.Contains("  bottom\n", Error("paint", map, overhang));
        // Without collision it says nothing of the ground, as a mirrored tree.
        AddMirrored(map, isSolid: false);
        Assert.Contains("  bottom\n", Error("paint", map, overhang));
        AddMirrored(map, isSolid: true);
        Assert.Equal(".......deef.../.abbc..aVbVef.pp/.deef....df.aVbV/.deef....df...", Paint(map, overhang));
        Assert.Contains($"no plain tile fits here, so these got mirrored ones, as the map has {Land}:{Id('a')}/V at 12,2:\n  {Land}:{Id('a')}/V for bottom-left\n    1: 7\n  {Land}:{Id('b')}/V for bottom\n    1: 8", output);

        // Another tile upside down says nothing of these. Grass would hang there. The tileset can allow it though.
        map = Map(("Art", "............../.abbc........./.deef........./.deef........."), ("Coll", "............../.XXXX........./.XXXX........./.XXXX........."));
        AddMirrored(map, isSolid: true, bottom: "qq");
        Assert.Contains("  bottom\n", Error("paint", map, overhang));
        Assert.Contains("  bottom\n", Error("paint", Allow(map, "hflip=\"1\" vflip=\"0\""), overhang));
        Assert.Contains("/.abbc..aVbVef.pp/", Paint(Allow(map, "vflip=\"1\""), overhang));
        Assert.Matches("mirrored ones, which [^ ]*.tsx allows:", output);
        // Each tile has to be shown.
        AddMirrored(map, isSolid: true, bottom: "bb");
        Assert.Contains("  bottom-left\n", Error("paint", map, overhang));

        // On a layer without gaps, they have to be there the right way up too.
        map = Map(("Art", "kkkkkkkkkkkkkk/kabbckkkkkkkkk/kdeefkkkkkkkkk/kdeefkkkkkkkkk"), ("Coll", "............../.XXXX........./.XXXX........./.XXXX........."));
        AddMirrored(map, isSolid: true);
        Assert.Contains("  bottom\n", Error("paint", map, overhang));
        AddMirrored(map, isSolid: true, top: "de");
        Assert.Contains("/kabbckkaVbVefk", Paint(map, overhang));

        // A plain tile from somewhere else in the map is better.
        map = Map(("Art", "............../.abbc........./.deef........./.deef.abbc..../.deef.ghhi..../.deef........./.deef........."), ("Coll", "............../.XXXX........./.XXXX........./.XXXX.XXXX..../.XXXX.XXXX..../.XXXX........./.XXXX........."));
        AddMirrored(map, isSolid: true);
        Assert.Contains("ghh", Paint(map, "--like 0,0,6,7 --layer Art --at 7,0 --draw ####|####|..##"));
        Assert.DoesNotContain("mirrored", output);
    }

    [Fact]
    public void AnEdgeThatStoodOnOtherGroundIsNoEdgeInTheOpen()
    {
        // d and e are at the bottom of the hill, on k. Below an overhang they would have no edge.
        const string overhang = "--like 0,0,6,4 --at 7,1 --draw ####|####|..##";
        var map = Map(("Art", "............../.abbc........./.deef........./.deef........./kkkkkkkkkkkkkk"), ("Coll", "............../.XXXX........./.XXXX........./.XXXX........./XXXXXXXXXXXXXX"));
        Edit("paint", map, overhang);
        Assert.Contains("they may not look like an edge here", output);
        AddMirrored(map, isSolid: true);
        Assert.Contains("/.deef..aVbVef", Paint(map, overhang));
        Assert.DoesNotContain("they may not look like an edge here", output);
        // On ground they stay.
        Assert.Contains("/.deef..deef", Paint(map, "--like 0,0,6,4 --box 7,2,4,2"));
        Assert.DoesNotContain("mirrored", output);
        // The same when that ground is on another layer.
        map = Map(("Back", "............../............../............../............../kkkkkkkkkkkkkk"), ("Art", "............../.abbc........./.deef........./.deef........./.............."), ("Coll", "............../.XXXX........./.XXXX........./.XXXX........./XXXXXXXXXXXXXX"));
        AddMirrored(map, isSolid: true);
        Edit("paint", map, overhang + " --layer Art");
        Assert.Contains("mirrored", output);
        // Painted again where that ground is, nothing changes.
        Edit("paint", map, "--like 0,0,6,4 --layer Art --box 1,1,4,3");
        Assert.Equal(Bytes(map), Bytes(edited));
        // A tile stays too when only its side is in the open where ground was: a from above has the same side.
        map = Map(("Art", "............../.abbc........./kdeef........./kdeef........./kkkkkkkkkkkkkk"), ("Coll", "............../.XXXX........./XXXXX........./XXXXX........./XXXXXXXXXXXXXX"));
        AddMirrored(map, isSolid: true);
        Assert.Contains("/kdeef..deef", Paint(map, "--like 1,0,5,4 --box 7,2,4,2"));
        Assert.DoesNotContain("mirrored", output);
    }

    [Theory]
    // Ground on another layer below, above, left and right of a block.
    [InlineData("......./......./......./......./kkkkkkk")]
    [InlineData("kkkkkkk/......./......./......./.......")]
    [InlineData("kk...../kk...../kk...../kk...../kk.....")]
    [InlineData(".....kk/.....kk/.....kk/.....kk/.....kk")]
    [InlineData("kk...../kk...../kk...../kk...../kkkkkkk")]
    [InlineData("......./......./......./......./.......")]
    public void GroundPaintedAgainAsItWasStaysTheSame(string back)
    {
        var solid = string.Concat(back.Select((c, i) => i / 8 is >= 1 and <= 3 && i % 8 is >= 2 and <= 4 ? 'X' : c == 'k' ? 'X' : c));
        var map = Allow(Map(("Back", back), ("Art", "......./..abc../..def../..ghi../......."), ("Coll", solid)), "hflip=\"1\" vflip=\"1\"");
        Edit("paint", map, "--like 1,0,5,5 --layer Art --box 2,1,3,3");
        Assert.Equal(Bytes(map), Bytes(edited));
        Assert.DoesNotContain("mirrored", output);
    }

    [Fact]
    public void ATopThatStoodBelowOtherGroundIsNoEdgeUpsideDown()
    {
        // The block fills the room between a ceiling and a floor, both on another layer.
        var map = Allow(Map(("Back", "kkkkk....../.........../.........../.........../kkkkk......"), ("Art", ".........../.abc......./.def......./.ghi......./..........."), ("Coll", "XXXXX....../.XXX......./.XXX......./.XXX......./XXXXX......")), "vflip=\"1\"");
        Edit("paint", map, "--like 0,0,5,5 --layer Art --box 7,1,3,3");
        Assert.Equal(".........../.abc...abc./.def...def./.ghi...ghi./...........", Rows(edited, "Art"));
    }

    /// <summary>A map in a project of its own, whose tileset gives the letter u a collision shape that the tool doesn't read.</summary>
    static string WithOddShape(string map, string tileset, string shape, string engine)
    {
        var folder = Directory.CreateTempSubdirectory("tmxcli-odd-").FullName;
        File.WriteAllText(Path.Combine(folder, "Game.csproj"), $"<Project><ItemGroup><PackageReference Include=\"{engine}\" /></ItemGroup></Project>");
        var content = Directory.CreateDirectory(Path.Combine(folder, "Content")).FullName;
        var tile = $"<tile id=\"{Id('u')}\" type=\"Coin\"><objectgroup><object id=\"1\" x=\"0\" y=\"0\" width=\"2\" height=\"2\"{shape}</object></objectgroup></tile>";
        File.WriteAllText(Path.Combine(content, tileset + ".tsx"), new Regex("(?=<wangsets>|</tileset>)").Replace(Bytes(FileOf(tileset)), tile, 1));
        File.WriteAllText(Path.Combine(content, "Map.tmx"), Bytes(map));
        return Path.Combine(content, "Map.tmx");
    }

    [Theory]
    [InlineData("><ellipse/>", "FlatRedBallDesktopGL")]
    [InlineData(" rotation=\"45\">", "FlatRedBall2.MonoGame")]
    public void AShapeThatIsNotSupportedDoesNotStopPainting(string shape, string engine)
    {
        // With a stored terrain.
        var set = Tileset("a=top-left b=top c=top-right d=left e=fill f=right g=bottom-left h=bottom i=bottom-right");
        var stored = WithOddShape(MapWith(set, ("Art", Empty(5, 5)), ("Coins", "...../u..../...../...../....u")), set, shape, engine);
        Cli.Run("paint", stored, stored, "--terrain", "Dirt", "--box", "1,1,3,3", "--to-layer", "Art");
        Assert.Equal("...../.abc./.def./.ghi./.....", Rows(stored, "Art"));

        // With an example. The coin is below one of the cells, which isn't in the open then.
        var map = Map(("Art", "............../.abbc........./.deef........./.deef........./kkkkkkkkkkkkkk"), ("Coins", "............../............../............../........u...../.............."), ("Coll", "............../.XXXX........./.XXXX........./.XXXX........./XXXXXXXXXXXXXX"));
        AddMirrored(map, isSolid: true);
        map = WithOddShape(map, Land, shape, engine);
        Assert.Contains("/.deef..aVe", Paint(map, "--like 0,0,6,4 --at 7,1 --draw ####|####|..## --layer Art"));
        // Such a tile in the example's box is no slope.
        map = WithOddShape(Map(("Art", "......../.abc..../.def..../.ghi..../........"), ("Coins", "......../......../..u...../......../........")), Land, shape, engine);
        Edit("paint", map, "--like 0,0,5,5 --layer Art --box 5,1,3,3");
        Assert.Contains("def", Rows(edited, "Art"));
    }

    [Theory]
    [InlineData("><ellipse/>")]
    [InlineData(" rotation=\"45\">")]
    public void AShapeThatIsNotSupportedDoesNotStopTheTilesetCommands(string shape)
    {
        var set = Path.Combine(Path.GetDirectoryName(WithOddShape(MapWith(Land, ("Art", ".")), Land, shape, "FlatRedBall2.MonoGame"))!, Land + ".tsx");
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(set)!, "art.png"), File.ReadAllBytes(Png(4, 64, (x, y) => 0x008000ff)));
        Cli.Run("tile", set, set, "--id", $"{Id('w')}", "--polygon", "0,2 2,0 2,2");
        Cli.Run("terrain", set, set, "--name", "Dirt", "--role", ToIds("w=slope"), "--role", ToIds("e=fill"), "--role", ToIds("u=top"));
        Cli.Run("terrain", set, set, "--name", "Dirt", "--find-under", "--box", "0,0,2,16", "--fill", $"{Id('e')}");
        Cli.Run("tileset", set, "--picture", NewSmallPath(".png"), "--outline", "--box", "0,9,2,3");
        // A slope that got such a shape later has no height to tell the tiles below it.
        File.WriteAllText(set, Regex.Replace(Bytes(set), $"(<tile id=\"{Id('w')}\"[^>]*>\\s*<objectgroup[^>]*>)[\\s\\S]*?(\\s*</objectgroup>)", $"$1<object id=\"1\" x=\"0\" y=\"0\" width=\"2\" height=\"2\"{shape}</object>$2"));
        Assert.Contains($"slope {Id('w')} has no plain collision shape", Assert.Throws<CliError>(() => Cli.Run("terrain", set, set, "--name", "Dirt", "--role", ToIds("2/H=under:w"))).Message);
    }
}

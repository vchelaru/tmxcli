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

    /// <summary>A block at 12,1 and 12,2 made of a tile and, below it, q upside down, which has the ground around it below it.</summary>
    static void AddMirrored(string map, bool isSolid, char top = 'p')
    {
        Cli.Run("set", map, map, "--layer", "Art", "--at", "12,1", "--tile", $"{Land}:{Id(top)}");
        Cli.Run("set", map, map, "--layer", "Art", "--at", "12,2", "--tile", $"{Land}:{Id('q')}", "--flip", "V");
        if (isSolid) Cli.Run("set", map, map, "--layer", "Coll", "--box", "12,1,1,2", "--tile", $"{Land}:{Id('X')}");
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
        Assert.Equal(".......deef.../.abbc..aVbVef.p./.deef....df.qV./.deef....df...", Paint(map, overhang));
        Assert.Contains($"no plain tile fits here, so these got mirrored ones, as the map has {Land}:{Id('q')}/V at 12,2:\n  {Land}:{Id('a')}/V for bottom-left\n    1: 7\n  {Land}:{Id('b')}/V for bottom\n    1: 8", output);

        // On a layer without gaps, q has to be there the right way up too.
        map = Map(("Art", "kkkkkkkkkkkkkk/kabbckkkkkkkkk/kdeefkkkkkkkkk/kdeefkkkkkkkkk"), ("Coll", "............../.XXXX........./.XXXX........./.XXXX........."));
        AddMirrored(map, isSolid: true);
        Assert.Contains("  bottom\n", Error("paint", map, overhang));
        AddMirrored(map, isSolid: true, top: 'q');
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
        // A tile stays too when only its side is in the open where ground was: a from above has the same side.
        map = Map(("Art", "............../.abbc........./kdeef........./kdeef........./kkkkkkkkkkkkkk"), ("Coll", "............../.XXXX........./XXXXX........./XXXXX........./XXXXXXXXXXXXXX"));
        AddMirrored(map, isSolid: true);
        Assert.Contains("/kdeef..deef", Paint(map, "--like 1,0,5,4 --box 7,2,4,2"));
        Assert.DoesNotContain("mirrored", output);
    }
}

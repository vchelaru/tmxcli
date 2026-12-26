using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>Tilesets that grow, come and go: map-tileset, refresh-tileset and the numbers that a map gives tiles.</summary>
public class MapTilesetTests
{
    const string Objects = " <objectgroup id=\"9\" name=\"Things\">\r\n  <object id=\"3\" gid=\"6\" x=\"0\" y=\"2\" width=\"2\" height=\"2\"/>\r\n  <object id=\"4\" gid=\"2147483650\" x=\"0\" y=\"2\" width=\"2\" height=\"2\"/>\r\n </objectgroup>\r\n";

    static string Name(string file) => Path.GetFileNameWithoutExtension(file);
    static string Error(params string[] args) => Assert.Throws<CliError>(() => Cli.Run(args)).Message;
    static string ErrorOfAnyKind(params string[] args) => Assert.ThrowsAny<CliError>(() => Cli.Run(args)).Message;

    static string Tileset(int tiles, string content = "", int columns = 2) => Write(
        $"<tileset name=\"x\" tilewidth=\"2\" tileheight=\"2\" tilecount=\"{tiles}\" columns=\"{columns}\"><image source=\"art.png\" width=\"4\" height=\"4\"/>{content}</tileset>", ".tsx");

    /// <summary>A map whose first tileset has 6 tiles, though the second one starts at 5.</summary>
    static (string Map, string Grown) Overlapping(string layers, string content = "")
    {
        var grown = Tileset(6, content);
        return (Write(MapXml(layers).Replace("one.tsx", Path.GetFileName(grown))), grown);
    }

    [Fact]
    public void PaintingATileOfAGrownTilesetMakesRoomFirst()
    {
        var layers = LayerXml("Zip", [1, 5, 6 | H, 0, 4, 8]) + CsvLayerXml("Csv", "1,5,0,\r\n4, 8,0", id: 2) + CsvLayerXml("Low", "1,2,3,\r\n4 ,0,0", id: 3) + Objects;
        var (map, grown) = Overlapping(layers);
        var output = NewSmallPath();
        Assert.Contains("two now starts at 7; 5 cells and 1 objects have new numbers", Cli.Run("set", map, output, "--layer", "Csv", "--at", "2,1", "--tile", Name(grown) + ":5").Replace("\"", ""));
        Assert.Equal([1, 7, 8 | H, 0, 4, 10], Gids(output, "Zip"));
        // Everything else is as it was, the first tileset's spacing and object 4 with its flipped tile 1 too.
        var zip = System.Text.RegularExpressions.Regex.Matches(Bytes(map), "H4s[^\r]*")[0].Value;
        var newZip = System.Text.RegularExpressions.Regex.Matches(Bytes(output), "H4s[^\r]*")[0].Value;
        Assert.Equal(Bytes(map).Replace(zip, newZip).Replace("firstgid=\"5\"", "firstgid=\"7\"").Replace("1,5,0,\r\n4, 8,0", "1,7,0,\r\n4, 10,6").Replace("gid=\"6\"", "gid=\"8\""), Bytes(output));
    }

    [Fact]
    public void NothingIsRenumberedWithoutNeed()
    {
        var (map, grown) = Overlapping(CsvLayerXml("A", "1,5,0,\r\n0,0,0"));
        var output = NewSmallPath();
        Cli.Run("set", map, output, "--layer", "A", "--at", "2,1", "--tile", Name(grown) + ":3");
        Assert.Equal(Bytes(map).Replace("0,0,0\r\n</data>", "0,0,4\r\n</data>"), Bytes(output));
    }

    [Fact]
    public void EveryWayToNameATileKnowsAboutGrownTilesets()
    {
        var (map, grown) = Overlapping(CsvLayerXml("A", "1,6,0,\r\n0,0,0") + Objects, "<tile id=\"5\" type=\"New\"/><tile id=\"0\" type=\"Old\"/><tile id=\"4\" type=\"Old\"/>");
        var output = NewSmallPath();
        Cli.Run("set", map, output, "--layer", "A", "--at", "0,1", "--type", "New");
        Assert.Contains($"{Name(grown)}:5", Cli.Run("tiles", output, "--layer", "A", "--at", "0,1"));
        Cli.Run("object", map, output, "--add", "tile", "--group", "Things", "--tile", Name(grown) + ":5", "--at", "0,0");
        Assert.Contains($"tile {Name(grown)}:5", Cli.Run("objects", output));
        Assert.Contains("tile two:1", Cli.Run("objects", output));

        // Cell 1,0 has the second tileset's tile, not the grown one's.
        Assert.Equal("none", Cli.Run("find", map, "--type", "New"));
        Assert.StartsWith("\"A\" 1 cells", Cli.Run("find", map, "--type", "Old").Replace("A 1", "\"A\" 1"));
        Assert.Contains("can't be in this map yet", ErrorOfAnyKind("find", map, "--tile", Name(grown) + ":5"));

        // Copied from a map where the same tileset has room.
        var source = Write(MapXml(CsvLayerXml("A", "6,0,0,\r\n0,0,0"), "").Replace("height=\"2\" nextlayerid=\"4\">", $"height=\"2\" nextlayerid=\"4\">\r\n <tileset firstgid=\"1\" source=\"{Path.GetFileName(grown)}\"/>"));
        Cli.Run("copy", map, output, "--layer", "A", "--from", source, "--box", "0,0,1,1", "--to", "0,1");
        Assert.Contains($"{Name(grown)}:5", Cli.Run("tiles", output, "--layer", "A", "--at", "0,1"));
    }

    [Fact]
    public void ACopyOfATilesetBesideAnotherMapIsTheSameTileset()
    {
        var folder = Directory.CreateDirectory(NewSmallPath(".dir")).FullName;
        var tsx = Write(Bytes(SmallTileset), ".tsx");
        string MapOf(string cells) => MapXml(CsvLayerXml("A", cells), "").Replace("height=\"2\" nextlayerid=\"4\">", $"height=\"2\" nextlayerid=\"4\">\r\n <tileset firstgid=\"1\" source=\"{Path.GetFileName(tsx)}\"/>");
        var (target, output, source) = (Write(MapOf("0,0,0,\r\n0,0,0")), NewSmallPath(), Path.Combine(folder, "other.tmx"));
        File.WriteAllText(source, MapOf("2,0,0,\r\n0,0,0"));
        var copy = Path.Combine(folder, Path.GetFileName(tsx));
        File.Copy(tsx, copy);
        Cli.Run("copy", target, output, "--layer", "A", "--from", source, "--box", "0,0,1,1", "--to", "0,1");
        Assert.Contains("\n0,0,0,\r\n2,0,0\r\n", Bytes(output));
        File.AppendAllText(copy, "<!-- changed -->");
        Assert.Contains("another file with other content", ErrorOfAnyKind("copy", target, output, "--layer", "A", "--from", source, "--box", "0,0,1,1", "--to", "0,1"));
    }

    [Fact]
    public void TilesetsOfOldTiledVersionsHaveNoCounts()
    {
        const string old = " <tileset firstgid=\"1\" name=\"old\" tilewidth=\"2\" tileheight=\"2\">\r\n  <image source=\"art.png\"{0}/>\r\n </tileset>\r\n";
        foreach (var size in new[] { "", " width=\"4\" height=\"4\"" })
        {
            var map = Write(MapXml(CsvLayerXml("A", "4,0,0,\r\n0,0,0"), "").Replace(" <layer", string.Format(old, size) + " <layer"));
            Assert.Contains("firstgid=1 tiles=4 embedded", Cli.Run("info", map));
            var png = NewSmallPath(".png");
            Cli.Run("render", map, png);
            Assert.Equal(10, ReadPng(png).Data[0]);
        }
        Assert.StartsWith("4 tiles of 2x2, 2 columns", Cli.Run("tileset", Write("<tileset name=\"old\" tilewidth=\"2\" tileheight=\"2\"><image source=\"art.png\"/></tileset>", ".tsx")));
    }

    [Fact]
    public void AddThenRemoveLeavesTheMapAsItWas()
    {
        var (map, output) = (Write(MapXml(LayerXml("A", [1, 5, 0, 0, 0, 0]))), NewSmallPath());
        var three = Tileset(4);
        Cli.Run("map-tileset", map, output, "--add", three);
        Assert.Equal(Bytes(map).Replace("two.tsx\"/>\r\n", $"two.tsx\"/>\r\n <tileset firstgid=\"9\" source=\"{Path.GetFileName(three)}\"/>\r\n"), Bytes(output));
        Assert.Contains("already", Error("map-tileset", output, output, "--add", three));
        Cli.Run("map-tileset", output, output, "--remove", Name(three));
        Assert.Equal(Bytes(map), Bytes(output));
    }

    [Fact]
    public void ATilesetInUseIsNotRemoved()
    {
        var map = Write(MapXml(CsvLayerXml("A", "1,5,0,\r\n0,0,8") + Objects));
        var message = Error("map-tileset", map, map, "--remove", "two");
        Assert.Contains("A: 2 cells: 1,0 2,1\n  objects: 1 by id: 3", message.Replace("\"", ""));
    }

    [Fact]
    public void SwapKeepsTileIdsAndMakesRoom()
    {
        var (map, output, big) = (Write(MapXml(CsvLayerXml("A", "1,5,0,\r\n0,4,8") + Objects)), NewSmallPath(), Tileset(10));
        Cli.Run("map-tileset", map, output, "--swap", "one=" + big);
        Assert.Equal(Bytes(map).Replace("one.tsx", Path.GetFileName(big)).Replace("firstgid=\"5\"", "firstgid=\"11\"").Replace("1,5,0,\r\n0,4,8", "1,11,0,\r\n0,4,14").Replace("gid=\"6\"", "gid=\"12\""), Bytes(output));

        var small = Tileset(3);
        Assert.Contains("A: 1 cells: 1,1", Error("map-tileset", map, output, "--swap", "one=" + small).Replace("\"", ""));

        // Into one that is there already.
        Cli.Run("map-tileset", map, output, "--swap", "one=" + Path.Combine(Path.GetDirectoryName(map)!, "two.tsx"));
        Assert.Equal(Bytes(map).Replace(" <tileset firstgid=\"1\" source=\"one.tsx\"/>\r\n", "").Replace("1,5,0,\r\n0,4,8", "5,5,0,\r\n0,8,8").Replace("gid=\"2147483650\"", "gid=\"2147483654\""), Bytes(output));
    }

    [Fact]
    public void SwapReplacesATilesetInsideTheMap()
    {
        var map = Write(MapXml(CsvLayerXml("A", "4,0,0,\r\n0,0,0"), "").Replace(" <layer", " <tileset firstgid=\"1\" name=\"in\" tilewidth=\"2\" tileheight=\"2\" tilecount=\"4\" columns=\"2\">\r\n  <image source=\"art.png\" width=\"4\" height=\"4\"/>\r\n </tileset>\r\n <layer"));
        var output = NewSmallPath();
        Cli.Run("map-tileset", map, output, "--swap", "in=" + SmallTileset);
        Assert.Equal(MapXml(CsvLayerXml("A", "4,0,0,\r\n0,0,0"), "one"), Bytes(output));
    }

    [Fact]
    public void ANewTilesetHasToResolveFromTheOutputFolder()
    {
        var folder = Directory.CreateDirectory(Path.Combine(FolderWithoutTilesets, "elsewhere")).FullName;
        var map = Write(MapXml(CsvLayerXml("A", "0,0,0,\r\n0,0,0"), ""));
        Assert.Contains("would not resolve", Error("map-tileset", map, Path.Combine(folder, "a.tmx"), "--add", SmallTileset));
    }

    /// <summary>A folder of its own with set.tsx, whose old image was 2x2 tiles, its new image, and level.tmx.</summary>
    static (string Set, string Map) Changed(int columns, int rows)
    {
        var folder = Directory.CreateDirectory(Path.Combine(FolderWithoutTilesets, "changed" + Name(NewSmallPath()))).FullName;
        File.Move(Png(columns * 2, rows * 2, (x, y) => (uint)(x / 2 * 0x40 + 1) << 24 | (uint)(y / 2 * 0x40 + 1) << 16 | 0xff), Path.Combine(folder, "set.png"));
        File.Copy(Path.Combine(Path.GetDirectoryName(SmallTileset)!, "two.tsx"), Path.Combine(folder, "two.tsx"));
        File.Copy(Path.Combine(Path.GetDirectoryName(SmallTileset)!, "art.png"), Path.Combine(folder, "art.png"));
        var (set, map) = (Path.Combine(folder, "set.tsx"), Path.Combine(folder, "level.tmx"));
        File.WriteAllText(set, """
            <tileset name="set" tilewidth="2" tileheight="2" tilecount="4" columns="2">
             <image source="set.png" width="4" height="4"/>
             <tile id="1" type="A"/>
             <tile id="2">
              <animation>
               <frame tileid="2" duration="9"/>
               <frame tileid="0" duration="9"/>
              </animation>
             </tile>
             <wangsets>
              <wangset name="w" type="mixed" tile="3">
               <wangcolor name="w" color="#ff0000" tile="-1" probability="1"/>
               <wangtile tileid="3" wangid="1,1,1,1,1,1,1,1"/>
              </wangset>
             </wangsets>
            </tileset>
            """.Replace("\r\n", "\n"));
        File.WriteAllText(map, MapXml(CsvLayerXml("A", "1,2,3,\r\n4,5,0")).Replace("one.tsx", "set.tsx"));
        return (set, map);
    }

    [Fact]
    public void AnImageThatGrewDownwardsKeepsItsIds()
    {
        var (set, map) = Changed(2, 3);
        var (before, mapBefore) = (Bytes(set), Bytes(map));
        Cli.Run("refresh-tileset", set, set, "--map", map);
        Assert.Equal(before.Replace("tilecount=\"4\"", "tilecount=\"6\"").Replace("height=\"4\"/>", "height=\"6\"/>"), Bytes(set));
        Assert.Equal(mapBefore.Replace("firstgid=\"5\"", "firstgid=\"7\"").Replace("4,5,0", "4,7,0"), Bytes(map));
        Assert.Contains("already matches", Cli.Run("refresh-tileset", set, set, "--map", map));
    }

    [Fact]
    public void AnImageThatGrewSidewaysMovesIdsInTheTilesetAndTheMaps()
    {
        var (set, map) = Changed(3, 2);
        var (before, mapBefore) = (Bytes(set), Bytes(map));
        Assert.Contains("level.tmx", Error("refresh-tileset", set, set));
        Assert.Equal(before, Bytes(set));

        Cli.Run("refresh-tileset", set, set, "--map", map);
        Assert.Equal(before.Replace("tilecount=\"4\" columns=\"2\"", "tilecount=\"6\" columns=\"3\"").Replace("width=\"4\" height=\"4\"/>", "width=\"6\" height=\"4\"/>")
            .Replace("id=\"3\"", "id=\"4\"").Replace("tile=\"3\"", "tile=\"4\"").Replace("id=\"2\"", "id=\"3\""), Bytes(set));
        Assert.Equal(mapBefore.Replace("firstgid=\"5\"", "firstgid=\"7\"").Replace("1,2,3,\r\n4,5,0", "1,2,4,\r\n5,7,0"), Bytes(map));
    }

    [Fact]
    public void AnImageThatLostTilesInUseIsRefused()
    {
        var (set, map) = Changed(2, 1);
        var (before, mapBefore) = (Bytes(set), Bytes(map));
        Assert.Contains("which have data in the tileset: 2,3", Error("refresh-tileset", set, set, "--map", map));
        File.WriteAllText(set, before.Remove(before.IndexOf(" <tile id=\"2\"", StringComparison.Ordinal)) + "</tileset>\n");
        Assert.Contains("A: 2 cells: 2,0 0,1", Error("refresh-tileset", set, set, "--map", map).Replace("\"", ""));
        Assert.Equal(mapBefore, Bytes(map));
    }

    [Fact]
    public void SwapOnOneLayerKeepsTheOldTilesetForTheOthers()
    {
        var map = Write(MapXml(LayerXml("A", [1, 2 | H, 5, 0, 0, 0]) + LayerXml("B", [1, 0, 0, 0, 0, 0], id: 2)));
        var other = NewSmallPath(".tsx");
        Cli.Run("new-tileset", Png(4, 4, (_, _) => 0xff0000ff), other, "--tile-size", "2,2");
        var output = NewSmallPath();
        var text = Cli.Run("map-tileset", map, output, "--swap", $"one={other}", "--layer", "A");
        var name = Path.GetFileNameWithoutExtension(other);
        Assert.Contains("  0: 0", Cli.Run("find", output, "--tile", $"{name}:0"));
        Assert.Equal([9, 10 | H, 5, 0, 0, 0], Gids(output, "A"));
        Assert.Equal(Gids(map, "B"), Gids(output, "B"));
        Assert.Contains("still one: B", text);
        Assert.Contains("--layer says where to --swap", Assert.Throws<CliError>(() => Cli.Run("map-tileset", map, output, "--add", other, "--layer", "A")).Message);
    }
}

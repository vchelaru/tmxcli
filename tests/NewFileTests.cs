using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>new-tileset and new-map.</summary>
public class NewFileTests
{
    const uint Red = 0xff0000ff, Blue = 0x0000ffff;

    static (string File, string Output) NewTileset(string image, params string[] args)
    {
        var file = NewSmallPath(".tsx");
        return (file, Cli.Run(["new-tileset", image, file, .. args]));
    }

    /// <summary>Blocks of solid color at places on a transparent sheet.</summary>
    static string Blocks(int width, int height, int size, params (int X, int Y)[] places) =>
        Png(width, height, (x, y) => places.Any(p => x >= p.X && y >= p.Y && x < p.X + size && y < p.Y + size) ? Red : 0);

    [Fact]
    public void TilesetIsWrittenAsTiledDoes()
    {
        var image = Blocks(24, 17, 8, (0, 0), (8, 0), (16, 8));
        var (file, output) = NewTileset(image, "--tile-size", "8,8", "--name", "A & B");
        Assert.Equal("6 tiles of 8x8, 3 columns, 2 rows\nThe image has 0 pixels at the right and 1 at the bottom that are no whole tile and aren't used", output);
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<tileset version=\"1.10\" name=\"A &amp; B\" tilewidth=\"8\" tileheight=\"8\" tilecount=\"6\" columns=\"3\">\n" +
            $" <image source=\"{Path.GetFileName(image)}\" width=\"24\" height=\"17\"/>\n</tileset>\n", Bytes(file));
        Assert.Contains("exists already", Assert.Throws<CliError>(() => Cli.Run("new-tileset", image, file, "--tile-size", "8,8")).Message);
    }

    [Fact]
    public void MarginAndSpacingReachTheRenderedMap()
    {
        // Two tiles of 2x3 pixels in a row, 1 pixel in and 2 apart. Everything between them is transparent.
        var image = Png(7, 4, (x, y) => y >= 1 && x is 1 or 2 ? Red : y >= 1 && x is 5 or 6 ? Blue : 0);
        var (file, output) = NewTileset(image, "--tile-size", "2,3", "--margin", "1", "--spacing", "2");
        Assert.StartsWith("2 tiles of 2x3, 2 columns, 1 rows", output);
        Assert.Contains("tileheight=\"3\" spacing=\"2\" margin=\"1\" tilecount=\"2\"", Bytes(file));

        var map = NewSmallPath();
        Cli.Run("new-map", map, "--size", "1,1", "--tileset", file, "--layer", "A");
        Cli.Run("set", map, map, "--layer", "A", "--at", "0,0", "--tile", $"{Path.GetFileNameWithoutExtension(file)}:1");
        var png = NewSmallPath(".png");
        Cli.Run("render", map, png);
        var picture = ReadPng(png);
        Assert.Equal((2, 3), (picture.Width, picture.Height));
        Assert.All(picture.Data.Chunk(4), p => Assert.Equal([0, 0, 255, 255], p));
    }

    [Fact]
    public void SheetsOffTheGridAreRefused()
    {
        var spaced = Blocks(40, 24, 8, (2, 2), (11, 2), (20, 11));
        Assert.Contains("They all do with --margin 2 --spacing 1", Assert.Throws<CliError>(() => NewTileset(spaced, "--tile-size", "8,8")).Message);
        Assert.StartsWith("8 tiles", NewTileset(spaced, "--tile-size", "8,8", "--margin", "2", "--spacing", "1").Output);

        var loose = Blocks(40, 40, 8, (0, 0), (13, 3), (23, 30));
        var message = Assert.Throws<CliError>(() => NewTileset(loose, "--tile-size", "8,8")).Message;
        Assert.StartsWith("2 of the 3 separate pieces", message);
        Assert.Contains("\n  13,3,8,8\n  23,30,8,8\nNo margin and spacing fits them all", message);
    }

    [Fact]
    public void AnOpaqueBackgroundIsPointedOut()
    {
        var image = Png(16, 16, (x, y) => x is >= 4 and < 12 && y is >= 8 and < 12 ? Red : Blue);
        Assert.Contains("If #0000ff, the color along its edges, is background", NewTileset(image, "--tile-size", "4,4").Output);
    }

    [Fact]
    public void MapLikeAnotherKeepsItsLayersAndFormat()
    {
        var like = Write(MapXml(
            LayerXml("Back", [1, 2, 3, 4, 5, 6], " visible=\"0\"") +
            CsvLayerXml("Front", "1,2,3,\r\n4,5,6", id: 2) +
            " <objectgroup id=\"3\" name=\"Things\">\r\n  <object id=\"7\" x=\"1\" y=\"1\"/>\r\n </objectgroup>\r\n"));
        var (map, set) = (NewSmallPath(), NewTileset(Blocks(4, 2, 2, (0, 0)), "--tile-size", "2,2").File);
        Assert.Equal($"4x1 cells of 2x2\ntilesets: one, two, {Path.GetFileNameWithoutExtension(set)}\nlayers: Back (hidden), Front, Things (objects)", Cli.Run("new-map", map, "--like", like, "--size", "4,1", "--tileset", set));
        var text = Bytes(map);
        Assert.Contains($" <tileset firstgid=\"9\" source=\"{Path.GetFileName(set)}\"/>\r\n <layer id=\"1\" name=\"Back\" width=\"4\" height=\"1\" visible=\"0\">", text);
        Assert.Contains("<data encoding=\"csv\">\r\n0,0,0,0\r\n</data>", text);
        Assert.Equal(new uint[4], Gids(map, "Back"));
        Assert.DoesNotContain("<object ", text);
    }

    [Fact]
    public void MapInAnotherFolderStillFindsItsTilesets()
    {
        var folder = Directory.CreateDirectory(Path.Combine(FolderWithoutTilesets, "deeper")).FullName;
        var map = Path.Combine(folder, "new.tmx");
        Cli.Run("new-map", map, "--like", SmallMap("A", 1, 1, 1, 1, 1, 1));
        Assert.Contains("source=\"../small/one.tsx\"", Bytes(map));
        Assert.Contains("one.tsx", Cli.Run("info", map));
    }

    [Fact]
    public void MapNeedsTilesOfItsCellSize() =>
        Assert.Contains("has 4x4 tiles but the map grid is 2x2", Assert.Throws<CliError>(() =>
            Cli.Run("new-map", NewSmallPath(), "--like", SmallMap("A", 0, 0, 0, 0, 0, 0), "--tileset", NewTileset(Blocks(8, 8, 4, (0, 0)), "--tile-size", "4,4").File)).Message);
}

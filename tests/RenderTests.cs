using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class RenderTests
{
    readonly string png = NewSmallPath(".png");

    /// <summary>The gray values of the top-left cell's 4 pixels.</summary>
    int[] TopLeftCell(string map, params string[] options)
    {
        Cli.Run(["render", map, png, "--box", "0,0,1,1", .. options]);
        var image = ReadPng(png);
        return [.. Enumerable.Range(0, 4).Select(i => (int)image.Data[i * 4])];
    }

    // Tile 0 of the art is 0 1 / 4 5.
    [Theory]
    [InlineData(1, new[] { 0, 1, 4, 5 })]
    [InlineData(1 | H, new[] { 1, 0, 5, 4 })]
    [InlineData(1 | V, new[] { 4, 5, 0, 1 })]
    [InlineData(1 | D, new[] { 0, 4, 1, 5 })]
    [InlineData(1 | H | D, new[] { 4, 0, 5, 1 })]
    public void DrawsFlips(uint gid, int[] expected) => Assert.Equal(expected, TopLeftCell(SmallMap("L", gid, 0, 0, 0, 0, 0)));

    [Fact]
    public void DrawsAnAnimatedTilesFirstFrame() => Assert.Equal([2, 3, 6, 7], TopLeftCell(SmallMap("L", 8, 0, 0, 0, 0, 0)));

    [Fact]
    public void DrawsTint()
    {
        var map = Write(MapXml(LayerXml("L", [4, 0, 0, 0, 0, 0], " tintcolor=\"#80ff8000\"")));
        Cli.Run("render", map, png);
        // Tile 3's first pixel has the gray value 10.
        Assert.Equal([10, 5, 0, 128], ReadPng(png).Data[..4]);
        // Over an opaque layer.
        Assert.Equal([5, 6, 9, 10], TopLeftCell(Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0]) + LayerXml("Top", [4, 0, 0, 0, 0, 0], " tintcolor=\"#80ffffff\"")))));
    }

    [Fact]
    public void DrawsOpacityAndHiddenLayersOnlyWhenAsked()
    {
        var map = Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0]) + LayerXml("Top", [4, 0, 0, 0, 0, 0], " visible=\"0\" opacity=\"0.5\"")));
        Assert.Equal([0, 1, 4, 5], TopLeftCell(map));
        Assert.Equal([5, 6, 9, 10], TopLeftCell(map, "--hidden"));
        Assert.Equal("6x4", Cli.Run("render", map, png, "--layer", "Top"));
        var image = ReadPng(png);
        Assert.Equal((6, 4, 10, 128, 0), (image.Width, image.Height, image.Data[0], image.Data[3], image.Data[^1]));
    }

    static string WithObjects(string objects, string group = "", string after = "") =>
        Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0]) + $" <objectgroup id=\"2\" name=\"O\"{group}>{objects}</objectgroup>\r\n" + after));

    [Fact]
    public void DrawsTileObjectsAmongTheLayers()
    {
        // Tile 3 is 10 11 / 14 15.
        const string tile = "<object id=\"1\" gid=\"4\" x=\"0\" y=\"2\" width=\"2\" height=\"2\"/>";
        Assert.Equal([10, 11, 14, 15], TopLeftCell(WithObjects(tile)));
        Assert.Equal([0, 1, 4, 5], TopLeftCell(WithObjects(tile), "--no-objects"));
        Assert.Equal([0, 1, 4, 5], TopLeftCell(WithObjects(tile), "--layer", "L"));
        Assert.Equal([0, 1, 4, 5], TopLeftCell(WithObjects(tile, " visible=\"0\"")));
        Assert.Equal([10, 11, 14, 15], TopLeftCell(WithObjects(tile, " visible=\"0\""), "--hidden"));
        // A layer after the group covers it.
        Assert.Equal([2, 3, 6, 7], TopLeftCell(WithObjects(tile, after: LayerXml("Top", [2, 0, 0, 0, 0, 0], id: 3))));
        // Flipped, at twice the size, and turned a quarter around its bottom left corner.
        Assert.Equal([11, 10, 15, 14], TopLeftCell(WithObjects(tile.Replace("\"4\"", $"\"{4 | H}\""))));
        Assert.Equal([10, 10, 10, 10], TopLeftCell(WithObjects(tile.Replace("y=\"2\" width=\"2\" height=\"2\"", "y=\"4\" width=\"4\" height=\"4\""))));
        Assert.Equal([14, 10, 15, 11], TopLeftCell(WithObjects(tile.Replace("y=\"2\"", "y=\"0\" rotation=\"90\""))));
        // The lower object is in front, whatever the order in the file.
        Assert.Equal([2, 3, 10, 11], TopLeftCell(WithObjects(tile.Replace("y=\"2\"", "y=\"3\"") + tile.Replace("\"4\"", "\"2\""))));
    }

    [Fact]
    public void SaysWhichTileObjectsItDrew()
    {
        const string tile = "<object id=\"1\" gid=\"4\" x=\"0\" y=\"2\" width=\"2\" height=\"2\"/>";
        var map = WithObjects(tile + "<object id=\"2\" gid=\"4\" x=\"0\" y=\"2\" width=\"2\" height=\"2\" visible=\"0\"/><object id=\"3\" x=\"0\" y=\"0\"/>");
        Assert.Equal("6x4\ntile objects: 1 drawn (--no-objects leaves them out), 1 not drawn, since they are hidden; --hidden draws them", Cli.Run("render", map, png));
        Assert.Equal("6x4\ntile objects: 0 drawn, 2 not drawn, since --layer draws only its layers", Cli.Run("render", map, png, "--layer", "L"));
        Assert.Equal("6x4", Cli.Run("render", WithObjects("<object id=\"3\" x=\"0\" y=\"0\"/>"), png));
        // An object whose tileset can't be drawn doesn't stop the picture.
        var broken = Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0]) + $" <objectgroup id=\"2\" name=\"O\">{tile.Replace("\"4\"", "\"9\"")}</objectgroup>\r\n", "one two missing"));
        Assert.Contains("tile objects: 0 drawn\n  object 1 not drawn: ", Cli.Run("render", broken, png));
    }

    [Fact]
    public void TakesTheOutputAsAnOptionToo()
    {
        var map = SmallMap("L", 1, 0, 0, 0, 0, 0);
        var edited = NewSmallPath();
        Cli.Run("render", map, "--out", png, "--scale", "2");
        Assert.Equal(12, ReadPng(png).Width);
        Cli.Run("set", "-o", edited, map, "--layer", "L", "--at", "1,0", "--type", "Door");
        Assert.Equal([1, 3, 0, 0, 0, 0], Gids(edited, "L"));
        Assert.Contains("expected 2 argument(s), got 3", Assert.Throws<CliError>(() => Cli.Run("render", map, png, "-o", png)).Message);
        Assert.Contains("unknown option --out", Assert.Throws<CliError>(() => Cli.Run("diff", map, "--out", map)).Message);
    }

    [Fact]
    public void ScaleRepeatsEachPixelOfTheMapAndItsMarkers()
    {
        var screen = Write("""{"NamedObjects":[{"InstanceName":"A","SourceClassType":"B","InstructionSaves":[{"Member":"X","Value":3}]}]}""", ".glsj");
        string[] options = ["--box", "1,0,2,2", "--layer", "L", "--glue", screen];
        var map = SmallMap("L", 1, 2, 3, 4, 1 | H, 2);
        Cli.Run(["render", map, png, .. options]);
        var plain = ReadPng(png);
        Assert.StartsWith("12x12\n", Cli.Run(["render", map, png, "--scale", "3", .. options]));
        var scaled = ReadPng(png);
        Assert.Equal((12, 12), (scaled.Width, scaled.Height));
        for (var i = 0; i < 144; i++) Assert.Equal(plain.Data[(i / 12 / 3 * 4 + i % 12 / 3) * 4], scaled.Data[i * 4]);
    }

    [Theory]
    [InlineData("0"), InlineData("9"), InlineData("1.5")]
    public void RefusesAScaleThatIsntOne(string scale) =>
        Assert.Contains("1 to 8", Assert.Throws<CliError>(() => TopLeftCell(SmallMap("L", 1, 0, 0, 0, 0, 0), "--scale", scale)).Message);

    [Fact]
    public void GridNumbersTheCellsAndMovesThePictureInByItsFrame()
    {
        var map = SmallMap("L", 1, 2, 3, 4, 1, 2);
        Cli.Run("render", map, png, "--scale", "8");
        var plain = ReadPng(png);
        Assert.EndsWith("grid: a line every 5 columns and 5 rows, at the left and top of the numbered cell", Cli.Run("render", map, png, "--scale", "8", "--grid"));
        var framed = ReadPng(png);
        // One digit of 5x7 pixels at scale 8, and 8 pixels around it.
        const int left = 5 * 8 + 8, top = 7 * 8 + 8;
        Assert.Equal((plain.Width + left * 2, plain.Height + top * 2), (framed.Width, framed.Height));
        for (var y = 0; y < plain.Height; y++)
            Assert.Equal(plain.Data.Chunk(4).Skip(y * plain.Width).Take(plain.Width), framed.Data.Chunk(4).Skip((top + y) * framed.Width + left).Take(plain.Width));
        Assert.Contains("--grid doesn't apply to --ids", Assert.Throws<CliError>(() => Cli.Run("render", map, png, "--ids", "--grid")).Message);
    }

    [Fact]
    public void GridDrawsALineAtEveryFifthCell()
    {
        var map = Write(MapXml("").Replace("width=\"3\" height=\"2\"", "width=\"12\" height=\"2\""));
        Cli.Run("render", map, png, "--scale", "8", "--box", "2,0,8,1", "--grid");
        var image = ReadPng(png);
        // Cells are 16 pixels wide, and column 5 is the fourth one.
        var row = Enumerable.Range(0, 128).Where(x => image.Data[((64 + 1) * image.Width + 48 + x) * 4] > 150).ToArray();
        Assert.Equal([48], row);
    }
}

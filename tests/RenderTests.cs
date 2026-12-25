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
}

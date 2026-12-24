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
}

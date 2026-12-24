using System.Text.RegularExpressions;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>set and copy.</summary>
public class CellEditTests
{
    readonly string map = SmallMap("L", 1, 5, 8 | H, 0, 6 | V | D, 3);
    readonly string output = NewSmallPath();

    [Fact]
    public void ABomAndNonAsciiTextSurviveAnEditAndTheOutputMayBeTheInput()
    {
        var file = Write("\u00EF\u00BB\u00BF" + MapXml(LayerXml("Caf\u00C3\u00A9", [1, 0, 0, 0, 0, 0])));
        var before = Bytes(file);
        Cli.Run("set", file, file, "--layer", "Café", "--at", "0,0", "--clear");
        Assert.Equal([0, 0, 0, 0, 0, 0], Gids(file, "Caf\u00C3\u00A9"));
        Assert.Equal(WithoutData(before), WithoutData(Bytes(file)));

        static string WithoutData(string text) => Regex.Replace(text, "H4sI\\S*", "");
    }

    [Fact]
    public void SetPaintsByTypeAndClears()
    {
        Assert.Equal("L: 4 cells changed", Cli.Run("set", map, output, "--layer", "L", "--box", "0,0,2,2", "--type", "Door"));
        Assert.Equal([3, 3, 8 | H, 3, 3, 3], Gids(output, "L"));
        Cli.Run("set", map, output, "--layer", "L", "--at", "2,0", "--clear");
        Assert.Equal([1, 5, 0, 0, 6 | V | D, 3], Gids(output, "L"));
    }

    [Theory]
    [InlineData("H", H), InlineData("v", V), InlineData("D", D), InlineData("HVD", H | V | D)]
    public void SetFlips(string flip, uint bits)
    {
        Cli.Run("set", map, output, "--layer", "L", "--at", "0,0", "--tile", "two:1", "--flip", flip);
        Assert.Equal(6 | bits, Gids(output, "L")[0]);
    }

    [Fact]
    public void CopyKeepsFlipsCopiesEmptyCellsAndReadsAnOverlappingBoxBeforeWriting()
    {
        Cli.Run("copy", map, output, "--layer", "L", "--box", "1,0,2,2", "--to", "0,0");
        Assert.Equal([5, 8 | H, 8 | H, 6 | V | D, 3, 3], Gids(output, "L"));
        Cli.Run("copy", map, output, "--layer", "L", "--box", "0,0,2,2", "--to", "1,0");
        Assert.Equal([1, 1, 5, 0, 0, 6 | V | D], Gids(output, "L"));
    }

    [Theory]
    [InlineData("h", new uint[] { 8, 5 | H, 1 | H, 3 | H, 6 | H | V | D, 0 })]
    [InlineData("v", new uint[] { 0, 6 | D, 3 | V, 1 | V, 5 | V, 8 | H | V })]
    public void CopyMirroredReversesCellsAndTogglesTheFlipOfTilesAlreadyFlipped(string direction, uint[] expected)
    {
        Cli.Run("copy", map, output, "--layer", "L", "--box", "0,0,3,2", "--to", "0,0", "--mirror", direction);
        Assert.Equal(expected, Gids(output, "L"));
        Cli.Run("copy", output, output, "--layer", "L", "--box", "0,0,3,2", "--to", "0,0", "--mirror", direction);
        Assert.Equal(Gids(map, "L"), Gids(output, "L"));
    }

    [Fact]
    public void CopyMirroredRendersAsTheMirrorImage()
    {
        var flipped = SmallMap("L", 1, 1 | D, 1 | H | D, 1 | V | D, 1 | H | V | D, 1 | H | V);
        Cli.Run("copy", flipped, output, "--layer", "L", "--box", "0,0,3,2", "--to", "0,0", "--mirror", "h");
        Assert.Equal(PixelRows(flipped).Select(row => row.Reverse()), PixelRows(output));

        static IEnumerable<IEnumerable<byte>> PixelRows(string file)
        {
            var png = NewSmallPath(".png");
            Cli.Run("render", file, png);
            var image = ReadPng(png);
            return image.Data.Where((_, i) => i % 4 == 0).Chunk(image.Width);
        }
    }

    [Fact]
    public void CopyBetweenMapsConvertsFirstgid()
    {
        var target = Write(MapXml(LayerXml("M", new uint[6]), tilesets: "two one"));
        Cli.Run("copy", target, output, "--from", map, "--layer", "L", "--to-layer", "M", "--box", "0,0,3,2", "--to", "0,0");
        Assert.Equal([5, 1, 4 | H, 0, 2 | V | D, 7], Gids(output, "M"));
        Assert.Equal("all cells are the same", Cli.Run("diff", map, Write(Bytes(output).Replace("\"M\"", "\"L\""))));
    }
}

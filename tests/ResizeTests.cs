using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class ResizeTests
{
    // 3x2 cells of 2x2 pixels, so 6x4 pixels.
    const string Objects = " <objectgroup id=\"3\" name=\"G\">\r\n" +
        "  <object id=\"1\" x=\"4\" y=\"0\" width=\"2\" height=\"2\"/>\r\n" +
        "  <object id=\"2\" x=\"-9\" y=\"0\" width=\"2\" height=\"2\"/>\r\n" +
        "  <object id=\"3\" x=\"1\" y=\"3\">\r\n   <polyline points=\"0,0 4,0\"/>\r\n  </object>\r\n </objectgroup>\r\n";
    readonly string map = Write(MapXml(LayerXml("L", [1, 2, 3 | H, 4, 5, 6]) + LayerXml("Same", [0, 7, 0, 0, 0, 0], id: 2) + Objects));
    readonly string output = NewSmallPath();

    [Fact]
    public void GrowKeepsEverythingElse()
    {
        Assert.Equal("3x2 -> 4x3, content moved by 0,0", Cli.Run("resize", map, output, "--size", "4,3"));
        Assert.Equal([1, 2, 3 | H, 0, 4, 5, 6, 0, 0, 0, 0, 0], Gids(output, "L"));
        Assert.Equal([0, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], Gids(output, "Same"));
        Assert.Equal(WithoutData(Bytes(map)).Replace("width=\"3\" height=\"2\"", "width=\"4\" height=\"3\""), WithoutData(Bytes(output)));
        var level = Level("Level6Map");
        var same = NewPath(level);
        Cli.Run("resize", level, same, "--size", "74,62");
        Assert.Equal(Bytes(level), Bytes(same));
    }

    [Theory]
    [InlineData("top-left", 0, 0), InlineData("top", 1, 0), InlineData("top-right", 3, 0), InlineData("left", 0, 1), InlineData("center", 1, 1)]
    [InlineData("right", 3, 1), InlineData("bottom-left", 0, 2), InlineData("bottom", 1, 2), InlineData("bottom-right", 3, 2)]
    public void AnchorsAndOffsetsMoveTilesAndObjects(string anchor, int x, int y)
    {
        Cli.Run("resize", map, output, "--size", "6,4", "--anchor", anchor);
        Assert.Equal(1u, Gids(output, "L")[y * 6 + x]);
        Assert.Contains($"<object id=\"1\" x=\"{4 + 2 * x}\" y=\"{2 * y}\"", Bytes(output));
        Assert.Contains($"<object id=\"2\" x=\"{-9 + 2 * x}\" y=\"{2 * y}\"", Bytes(output));
        var byOffset = NewSmallPath();
        Cli.Run("resize", map, byOffset, "--size", "6,4", "--offset", $"{x},{y}");
        Assert.Equal(Bytes(output), Bytes(byOffset));
    }

    [Fact]
    public void MovingAnObjectAddsNoRoundingNoise()
    {
        var file = Write(Bytes(map).Replace("x=\"4\" y=\"0\"", "x=\"4\" y=\"228.667\""));
        Cli.Run("resize", file, output, "--size", "3,18", "--anchor", "bottom");
        Assert.Contains("y=\"260.667\"", Bytes(output));
    }

    [Fact]
    public void CuttingOffContentIsRefusedWithAListUnlessCropping()
    {
        var error = Assert.Throws<CliError>(() => Cli.Run("resize", map, output, "--size", "2,2"));
        Assert.EndsWith("--crop to lose them:\n  L 2 cells, bounds 2,0,1,2\n  G object 1 rectangle at 4,0 size 2,2", error.Message);
        Assert.False(File.Exists(output));

        Assert.EndsWith("cut off 2 cells and 1 objects", Cli.Run("resize", map, output, "--size", "2,2", "--crop"));
        Assert.Equal([1, 2, 4, 5], Gids(output, "L"));
        // The polyline is still partly on the map, and object 2 never was.
        Assert.DoesNotContain("<object id=\"1\"", Bytes(output));
        Assert.Contains("<object id=\"2\" x=\"-9\" y=\"0\"", Bytes(output));
        Assert.Contains("<object id=\"3\" x=\"1\" y=\"3\"", Bytes(output));
    }

    [Fact]
    public void CropOnTheTopLeft()
    {
        Cli.Run("resize", map, output, "--size", "2,1", "--anchor", "bottom-right", "--crop");
        Assert.Equal([5, 6], Gids(output, "L"));
        Assert.Contains("<object id=\"3\" x=\"-1\" y=\"1\"", Bytes(output));
    }

    [Fact]
    public void APointOnTheNewEdgeStaysAndOnePastItIsCutOff()
    {
        var file = Write(MapXml(LayerXml("L", new uint[6]) + " <objectgroup id=\"3\" name=\"G\">\r\n  <object id=\"1\" x=\"4\" y=\"1\">\r\n   <point/>\r\n  </object>\r\n </objectgroup>\r\n"));
        Assert.Equal("3x2 -> 2x2, content moved by 0,0", Cli.Run("resize", file, output, "--size", "2,2"));
        Assert.Contains("object 1 point at 4,1", Assert.Throws<CliError>(() => Cli.Run("resize", file, output, "--size", "1,2")).Message);
    }

    static string WithoutData(string text) => System.Text.RegularExpressions.Regex.Replace(text, "H4sI\\S*", "");
}

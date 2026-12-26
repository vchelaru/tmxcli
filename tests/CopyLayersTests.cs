using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class CopyLayersTests
{
    readonly string output = NewSmallPath();
    // C is hidden, as GameplayLayer is in the game's maps.
    readonly string map = Write(MapXml(LayerXml("A", [1, 2, 0, 0, 0, 0]) + LayerXml("B", [3, 3, 3, 3, 3, 3], id: 2) + LayerXml("C", [0, 4, 0, 0, 0, 0], " visible=\"0\"", 3)));

    static string Refusal(params string[] args) => Assert.Throws<CliError>(() => Cli.Run(args)).Message;

    [Fact]
    public void CopiesTheNamedLayers()
    {
        Assert.Equal("A: 2 cells changed\nC: 1 cells changed", Cli.Run("copy", map, output, "--layer", "A", "--layer", "C", "--layer", "A", "--box", "0,0,2,1", "--to", "1,1", "--mirror", "h"));
        Assert.Equal([1, 2, 0, 0, 2 | H, 1 | H], Gids(output, "A"));
        Assert.Equal([0, 4, 0, 0, 4 | H, 0], Gids(output, "C"));
        Assert.Equal(Gids(map, "B"), Gids(output, "B"));
    }

    [Fact]
    public void CopiesEveryLayerFromAnotherMap()
    {
        // The target has the tilesets the other way around, and a layer of its own.
        var target = Write(MapXml(LayerXml("C", new uint[6]) + LayerXml("Own", [1, 1, 1, 1, 1, 1], id: 2) + LayerXml("B", new uint[6], id: 3) + LayerXml("A", new uint[6], id: 4), tilesets: "two one"));
        Assert.Equal("A: 2 cells changed\nB: 3 cells changed\nC: 1 cells changed", Cli.Run("copy", target, output, "--from", map, "--all-layers", "--box", "0,0,3,1", "--to", "0,1"));
        Assert.Equal([0, 0, 0, 5, 6, 0], Gids(output, "A"));
        Assert.Equal([0, 0, 0, 0, 8, 0], Gids(output, "C"));
        Assert.Equal(Gids(target, "Own"), Gids(output, "Own"));
    }

    [Fact]
    public void RefusesLayersTheTargetLacks()
    {
        var target = SmallMap("A", 0, 0, 0, 0, 0, 0);
        Assert.Contains("has no layer named B or C", Refusal("copy", target, output, "--from", map, "--all-layers", "--box", "0,0,1,1", "--to", "0,0"));
        Assert.False(File.Exists(output));
    }

    [Theory]
    [InlineData("single --layer", "--layer", "A", "--layer", "B", "--to-layer", "C"), InlineData("single --layer", "--all-layers", "--to-layer", "C")]
    [InlineData("exactly one of", "--all-layers", "--layer", "A"), InlineData("say which layers to copy", "--mirror", "h")]
    public void RefusesOptionsThatDontGoTogether(string message, params string[] options) =>
        Assert.Contains(message, Refusal(["copy", map, output, "--box", "0,0,1,1", "--to", "0,0", .. options]));
}

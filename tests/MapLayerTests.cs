using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class MapLayerTests
{
    readonly string output = NewSmallPath();
    readonly string map = Write(MapXml(LayerXml("Ground", [1, 0, 0, 0, 0, 0]) + LayerXml("Boots_A", [2, 0, 0, 0, 0, 0], id: 2) + LayerXml("Boots_B", [3, 0, 0, 0, 0, 0], id: 3) +
        LayerXml("Hats_Ground", new uint[6], id: 4) + LayerXml("Hats_A", new uint[6], id: 5) + LayerXml("Hats_B", new uint[6], id: 6)));

    string Copy(params string[] options) => Cli.Run(["copy", map, output, "--box", "0,0,1,1", "--to", "2,1", .. options]);
    string Refusal(params string[] options) => Assert.Throws<CliError>(() => Copy(options)).Message;

    [Fact]
    public void CopiesTheLayersThatThePatternAndPairsMatch()
    {
        Assert.Equal("Ground -> Hats_Ground: 1 cells changed\nBoots_A -> Hats_A: 1 cells changed\nBoots_B -> Hats_B: 1 cells changed",
            Copy("--map-layer", "Boots_*=Hats_*", "--map-layer", "Ground=Hats_Ground", "--mirror", "h"));
        Assert.Equal([0, 0, 0, 0, 0, 1 | H], Gids(output, "Hats_Ground"));
        Assert.Equal([0, 0, 0, 0, 0, 3 | H], Gids(output, "Hats_B"));
        Assert.Equal(Gids(map, "Boots_B"), Gids(output, "Boots_B"));
    }

    [Fact]
    public void AFullNameWinsAndOtherChosenLayersKeepTheirNames() =>
        Assert.Equal("Ground: 1 cells changed\nBoots_A -> Hats_Ground: 1 cells changed\nBoots_B -> Hats_B: 1 cells changed",
            Copy("--layer", "Ground", "--layer", "Boots_A", "--layer", "Boots_B", "--map-layer", "Boots_*=Hats_*", "--map-layer", "Boots_A=Hats_Ground"));

    [Fact]
    public void CopiesFromAnotherMapToALayerTheBatchAdded()
    {
        var lines = Write($"layer --add Capes_A\ncopy --from '{map}' --map-layer Boots_A=Capes_A --box 0,0,1,1 --to 1,1", ".txt");
        Cli.Run("batch", SmallMap("L", 0, 0, 0, 0, 0, 0), output, "--file", lines);
        Assert.Equal([0, 0, 0, 0, 2, 0], Gids(output, "Capes_A"));
    }

    [Theory]
    [InlineData("has no layer named Capes_A or Capes_B", "Boots_*=Capes_*"), InlineData("Boots_A and Boots_B would both be written to Hats_A", "Boots_*=Hats_A")]
    [InlineData("matches none of the layers", "Boot_*=Hats_*"), InlineData("<from>=<to>", "Boots_A"), InlineData("at most one *", "*_*=Hats_*"), InlineData("needs one on the left", "Boots_A=Hats_*")]
    public void Refuses(string message, string pair)
    {
        Assert.Contains(message, Refusal("--map-layer", pair));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void RefusesATargetThatAChosenLayerAlreadyWrites() =>
        Assert.Contains("Boots_A and Hats_A would both be written to Hats_A", Refusal("--all-layers", "--map-layer", "Boots_A=Hats_A"));

    [Fact]
    public void RefusesToLayerWithMapLayer() => Assert.Contains("without --map-layer", Refusal("--layer", "Boots_A", "--to-layer", "Hats_A", "--map-layer", "Boots_A=Hats_B"));
}

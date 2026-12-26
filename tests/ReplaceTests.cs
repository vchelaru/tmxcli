using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class ReplaceTests : LetterMaps
{
    readonly string map = Map(("Ground", "abab/kkab"), ("Deco", "a..b/...."));

    [Fact]
    public void ReplacesSeveralTilesAtOnceOnEveryLayer()
    {
        Edit("replace", map, $"--tile {Land}:0={Land}:1 --tile {Land}:1={Land}:0");
        Assert.Equal("baba/kkba", Rows(edited, "Ground"));
        Assert.Equal("b..a/....", Rows(edited, "Deco"));
        Assert.Contains($"  {Land}:0 -> {Land}:1 x4\n", output);
    }

    [Fact]
    public void KeepsToALayerAndABox()
    {
        Edit("replace", map, $"--tile {Land}:0={Land}:9 --layer Ground --box 1,0,3,2");
        Assert.Equal($"ab{Letters[10]}b/kk{Letters[10]}b", Rows(edited, "Ground"));
        Assert.Equal("a..b/....", Rows(edited, "Deco"));
    }

    [Fact]
    public void KeepsFlips()
    {
        var flipped = SmallMap("L", 1 | H, 2, 0, 0, 0, 0);
        var changed = NewSmallPath();
        Cli.Run("replace", flipped, changed, "--tile", "one:0=one:2");
        Assert.Equal([3 | H, 2, 0, 0, 0, 0], Gids(changed, "L"));
    }

    [Fact]
    public void RefusesATileThatIsntThere() =>
        Assert.Contains($"{Land}:10 isn't in Deco", Error("replace", map, $"--tile {Land}:10={Land}:1 --layer Deco"));
}

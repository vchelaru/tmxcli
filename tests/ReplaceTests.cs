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

    [Fact]
    public void SetTakesTheOnlyTileOfATypeThatTheMapUses()
    {
        var map = SmallMap("L", 1, 0, 0, 0, 0, 0);
        var text = Bytes(map);
        var set = Path.GetFileNameWithoutExtension(Write("""
            <tileset name="x" tilewidth="2" tileheight="2" tilecount="4" columns="2"><image source="art.png" width="4" height="4"/>
            <tile id="0" type="Solid"/><tile id="1" type="Solid"/><tile id="2" type="Rare"/><tile id="3" type="Rare"/></tileset>
            """, ".tsx"));
        File.WriteAllText(map, text.Replace("one.tsx", $"{set}.tsx"));
        var changed = NewSmallPath();
        Assert.Contains($"with {set}:0, the only one of the 2 tiles with type Solid that this map uses (1 times before)", Cli.Run("set", map, changed, "--layer", "L", "--at", "2,1", "--type", "Solid"));
        Assert.Equal([1, 0, 0, 0, 0, 1], Gids(changed, "L"));
        Assert.Contains("2 tiles have type Rare; pass one with --tile", Assert.Throws<CliError>(() => Cli.Run("set", map, changed, "--layer", "L", "--at", "2,1", "--type", "Rare")).Message);
    }
}

using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>new-map with what it keeps of the map it is like, on its own and in a batch.</summary>
public class KeepTests : LetterMaps
{
    // A room with walls k, a sky s over a hill t, and a block ab in the middle.
    readonly string like = Map(
        ("Sky", "ssssssssss/ssssssssss/ssssssssss/tttttttttt/tttttttttt/tttttttttt/tttttttttt/tttttttttt"),
        ("Ground", "kkkkkkkkkk/k........k/k........k/k...ab...k/k........k/k........k/k........k/kkkkkkkkkk"),
        ("Collision", "XXXXXXXXXX/X........X/X........X/X...XX...X/X........X/X........X/X........X/XXXXXXXXXX"));
    readonly string made = NewSmallPath();

    [Fact]
    public void KeepsALayerAndTheBorderInABiggerMap()
    {
        var text = Cli.Run("new-map", made, "--like", like, "--size", "12,10", "--keep-layer", "Sky", "--keep-border");
        Assert.Equal("kkkkkkkkkkkk/" + string.Concat(Enumerable.Repeat("k..........k/", 8)) + "kkkkkkkkkkkk", Rows(made, "Ground"));
        Assert.Equal("XXXXXXXXXXXX/" + string.Concat(Enumerable.Repeat("X..........X/", 8)) + "XXXXXXXXXXXX", Rows(made, "Collision"));
        var sky = Rows(made, "Sky").Split('/');
        Assert.Equal((10, "ssssssssssss", "tttttttttttt"), (sky.Length, sky[0], sky[9]));
        Assert.DoesNotContain(".", Rows(made, "Sky"));
        Assert.DoesNotContain("lack", text);
        Assert.Contains("kept whole: Sky\nkept border: left 1, top 1, right 1, bottom 1 cells", text);
    }

    [Fact]
    public void KeepsSomeSidesOfTheBorder()
    {
        Assert.DoesNotContain("lack", Cli.Run("new-map", made, "--like", like, "--size", "12,8", "--keep-side", "left,right,top"));
        Assert.Equal("kkkkkkkkkkkk/" + string.Concat(Enumerable.Repeat("k..........k/", 6)) + "k..........k", Rows(made, "Ground"));
        Assert.Contains("give --keep-side alone", Assert.Throws<CliError>(() => Cli.Run("new-map", NewSmallPath(), "--like", like, "--keep-border", "--keep-side", "left")).Message);
        Assert.Contains("--keep-side takes left, right, top and bottom", Assert.Throws<CliError>(() => Cli.Run("new-map", NewSmallPath(), "--like", like, "--keep-side", "")).Message);
    }

    [Fact]
    public void KeepsTheBorderInASmallerMap()
    {
        Cli.Run("new-map", made, "--like", like, "--size", "5,4", "--keep-border");
        Assert.Equal("kkkkk/k...k/k...k/kkkkk", Rows(made, "Ground"));
        Assert.Equal("sssss/s...s/t...t/ttttt", Rows(made, "Sky"));
        Assert.Contains("no room for the border", Assert.Throws<CliError>(() => Cli.Run("new-map", NewSmallPath(), "--like", like, "--size", "1,4", "--keep-border")).Message);
    }

    [Fact]
    public void KeepingNeedsAMapToKeepFrom() =>
        Assert.Contains("that --like names", Assert.Throws<CliError>(() => Cli.Run("new-map", made, "--size", "5,4", "--keep-border")).Message);

    [Fact]
    public void ABatchCanStartWithANewMap()
    {
        var lines = Write($"# a level\nnew-map --like '{like}' --size 5,4\nset --layer Ground --at 1,1 --tile {Land}:10\n", ".txt");
        Assert.StartsWith("line 2: 5x4 cells of 2x2\n", Cli.Run("batch", made, "--file", lines));
        Assert.Equal("...../.k.../...../.....", Rows(made, "Ground").Replace(Letters[11], 'k'));
        Assert.Contains("exists already", Assert.Throws<CliError>(() => Cli.Run("batch", made, "--file", lines)).Message);
        Assert.Contains("takes only the path of the new map", Assert.Throws<CliError>(() => Cli.Run("batch", like, made, "--file", lines)).Message);
    }

    [Fact]
    public void ABatchWithoutANewMapNeedsBothPathsAndANewMapComesFirst()
    {
        Assert.Contains("give <in.tmx> and <out.tmx>", Assert.Throws<CliError>(() => Cli.Run("batch", made, "--file", Write("set --layer A --at 0,0 --clear", ".txt"))).Message);
        Assert.Contains("only be the first line", Assert.Throws<CliError>(() => Cli.Run("batch", like, made, "--file", Write($"insert --rows 1 --at 1\nnew-map --like {like}", ".txt"))).Message);
        Assert.False(File.Exists(made));
    }

    [Fact]
    public void ASmallerMapKeepsThingsWhole()
    {
        Cli.Run("new-map", made, "--like", Map(("Deco", "....adda.....")), "--size", "12,1", "--keep-layer", "Deco");
        Assert.Contains("adda", Rows(made, "Deco"));
    }
}

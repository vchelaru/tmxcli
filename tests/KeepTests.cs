using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>new-map with what it keeps of the map it is like, on its own and in a batch.</summary>
public class KeepTests : LetterMaps
{
    readonly string like = Map(
        ("Sky", "ssssssssss/ssssssssss/ssssssssss/tttttttttt/tttttttttt/tttttttttt/tttttttttt/tttttttttt"),
        ("Ground", "kkkkkkkkkk/k........k/k........k/k...ab...k/k........k/k........k/k........k/kkkkkkkkkk"),
        ("Collision", "XXXXXXXXXX/X........X/X........X/X...XX...X/X........X/X........X/X........X/XXXXXXXXXX"));
    readonly string made = NewSmallPath();

    [Theory]
    [InlineData("4,3", "ab../de../..k.", "kept: Sky")]
    [InlineData("2,1", "ab", "kept: Sky without 3 cells that are outside of the new size")]
    public void AKeptLayerKeepsItsTopLeftPartInAMapOfAnotherSize(string size, string sky, string said)
    {
        var text = Cli.Run("new-map", made, "--like", Map(("Sky", "ab./de./..k"), ("Ground", "kkk/kkk/kkk")), "--size", size, "--keep-layer", "Sky");
        Assert.Equal(sky, Rows(made, "Sky"));
        Assert.DoesNotContain("k", Rows(made, "Ground"));
        Assert.EndsWith("\n" + said, text);
    }

    [Fact]
    public void KeepingNeedsAMapToKeepFrom() =>
        Assert.Contains("that --like names", Assert.Throws<CliError>(() => Cli.Run("new-map", made, "--size", "5,4", "--keep-layer", "Sky")).Message);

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
}

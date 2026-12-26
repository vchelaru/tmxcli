using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>tileset and tile.</summary>
public class TilesetTests
{
    const string Animated = "  <tile id=\"1\" type=\"A\" probability=\"0.5\">\n    <properties>\n      <property name=\"Name\" value=\"Walk\" />\n    </properties>\n    <animation>\n      <frame tileid=\"1\" duration=\"9\" />\n    </animation>\n  </tile>\n";
    const string Shaped = "  <tile id=\"3\">\n    <objectgroup><object id=\"0\" x=\"0\" y=\"0\"/></objectgroup>\n  </tile>\n";
    static readonly string Original = Tsx(Animated + Shaped);

    static string Tsx(string tiles, string version = "1.10") =>
        $"<tileset version=\"{version}\" name=\"x\" tilewidth=\"2\" tileheight=\"2\" tilecount=\"6\" columns=\"2\">\n  <image source=\"art.png\" width=\"4\" height=\"4\" />\n{tiles}  <wangsets>\n    <wangset name=\"w\" />\n  </wangsets>\n</tileset>\n";

    static string Edit(string tileset, params string[] args)
    {
        var output = NewSmallPath(".tsx");
        Cli.Run(["tile", Write(tileset, ".tsx"), output, .. args]);
        return Bytes(output);
    }

    [Fact]
    public void Lists()
    {
        var file = Write(Original, ".tsx");
        Assert.Equal("6 tiles of 2x2, 2 columns, art.png\n1 type=A probability=0.5 animated\n  Name = Walk\n3 shapes=1", Cli.Run("tileset", file));
        Assert.Equal("6 tiles of 2x2, 2 columns, art.png\n3 shapes=1\n2 has no data", Cli.Run("tileset", file, "--id", "2", "--id", "3"));
        Assert.Equal("6 tiles of 2x2, 2 columns, art.png", Cli.Run("tileset", file, "--type", "B"));
    }

    [Fact]
    public void SetThenClearOnATileWithData()
    {
        var set = Original.Replace("type=\"A\" probability=\"0.5\"", "type=\"B\" probability=\"2\"");
        Assert.Equal(set, Edit(Original, "--id", "1", "--type", "B", "--probability", "2"));
        Assert.Equal(Original, Edit(set, "--id", "1", "--type", "A", "--probability", ".5"));
        Assert.Equal(Original.Replace(" type=\"A\" probability=\"0.5\"", ""), Edit(Original, "--id", "1", "--type", "", "--probability", "1"));

        var typed = Original.Replace("<tile id=\"3\">", "<tile id=\"3\" type=\"S\">");
        Assert.Equal(typed, Edit(Original, "--id", "3", "--type", "S"));
        Assert.Equal(Original, Edit(typed, "--id", "3", "--type", ""));
    }

    [Fact]
    public void NewTilesGoInIdOrderAndLeaveWhenEmptied()
    {
        const string zero = "  <tile id=\"0\" type=\"S\" probability=\"0\" />\n", two = "  <tile id=\"2\" type=\"S\" probability=\"0\" />\n", five = "  <tile id=\"5\" type=\"S\" probability=\"0\" />\n";
        var all = Tsx(zero + Animated + two + Shaped + five);
        string[] ids = ["--id", "5", "--id", "0", "--id", "2"];
        Assert.Equal(all, Edit(Original, [.. ids, "--type", "S", "--probability", "0"]));
        Assert.Equal(Original, Edit(all, [.. ids, "--type", "", "--probability", "1"]));
        Assert.Equal(all.Replace("type=\"S\" ", ""), Edit(all, [.. ids, "--type", ""]));
        Assert.Equal(Original, Edit(Original, [.. ids, "--type", ""]));
        Assert.Equal(Tsx(five), Edit(Tsx(""), "--id", "5", "--type", "S", "--probability", "0"));
    }

    [Fact]
    public void Properties()
    {
        const string block = "    <properties>\n      <property name=\"P\" type=\"int\" value=\"3\" />\n    </properties>\n";
        var set = Tsx("  <tile id=\"0\">\n" + block + "  </tile>\n" + Animated.Replace("    </properties>", "      <property name=\"P\" type=\"int\" value=\"3\" />\n    </properties>") + Shaped.Replace("\"3\">\n", "\"3\">\n" + block));
        string[] ids = ["--id", "0", "--id", "1", "--id", "3"];
        Assert.Equal(set, Edit(Original, [.. ids, "--prop", "P:int=3"]));
        Assert.Equal(Original, Edit(set, [.. ids, "--remove-prop", "P"]));
    }

    [Fact]
    public void ATilesetWhoseImageIsAlreadyMissingCanBeEdited() =>
        Assert.Contains("type=\"S\"", Edit(Original.Replace("art.png", "../gone/art.png"), "--id", "0", "--type", "S"));

    [Fact]
    public void Tiled19WritesClass()
    {
        Assert.Contains("<tile id=\"0\" class=\"S\" />", Edit(Tsx(Shaped, "1.9"), "--id", "0", "--type", "S"));
        Assert.Contains("<tile id=\"0\" class=\"S\" />", Edit(Tsx(Animated.Replace("type=", "class=")), "--id", "0", "--type", "S"));
        Assert.Contains("<tile id=\"1\" class=\"S\" ", Edit(Tsx(Animated.Replace("type=", "class=")), "--id", "1", "--type", "S"));
    }

    [Fact]
    public void SampleTilesetsAreByteIdenticalAfterSettingAndClearingEveryTile()
    {
        Assert.Equal(3, SampleTilesets.Length);
        foreach (var file in SampleTilesets)
        {
            var output = NewPath(file, ".tsx");
            string[] ids = [.. Enumerable.Range(0, 200).SelectMany(i => new[] { "--id", $"{i}" })];
            Cli.Run(["tile", file, output, .. ids, "--prop", "Test=1"]);
            Assert.NotEqual(Bytes(file), Bytes(output));
            Cli.Run(["tile", output, output, .. ids, "--remove-prop", "Test"]);
            Assert.True(Bytes(file) == Bytes(output), file);
        }
    }
}

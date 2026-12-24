using System.Text.RegularExpressions;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class LayerEditTests
{
    static readonly string L = LayerXml("L", [1, 0, 0, 0, 0, 0]);
    static readonly string M = LayerXml("M", [2, 0, 0, 0, 0, 0], id: 9);
    const string Group = " <objectgroup id=\"3\" name=\"G\"/>\r\n";
    static readonly string Original = MapXml(L + Group + M);

    static string Edit(string map, params string[] args)
    {
        var output = NewSmallPath();
        Cli.Run(["layer", Write(map), output, .. args]);
        return Bytes(output);
    }

    [Fact]
    public void Rename() => Assert.Equal(MapXml(L.Replace("\"L\"", "\"A&amp;B\"") + Group + M), Edit(Original, "--rename", "L", "--name", "A&B"));

    [Fact]
    public void Move()
    {
        Assert.Equal(MapXml(Group + M + L), Edit(Original, "--move", "L", "--above", "M"));
        Assert.Equal(MapXml(M + L + Group), Edit(Original, "--move", "M", "--below", "L"));
        Assert.Equal(MapXml(L + M), Edit(MapXml(L + M), "--move", "L", "--below", "M"));
    }

    [Fact]
    public void Remove() => Assert.Equal(MapXml(Group + M), Edit(Original, "--remove", "L"));

    [Fact]
    public void HideThenShow()
    {
        var hidden = MapXml(L.Replace("height=\"2\"", "height=\"2\" visible=\"0\"") + Group + M);
        Assert.Equal(hidden, Edit(Original, "--hide", "L"));
        Assert.Equal(Original, Edit(hidden, "--show", "L"));
        Assert.Equal(hidden, Edit(hidden, "--hide", "L"));
        Assert.Equal(Original, Edit(Original, "--show", "L"));
    }

    [Fact]
    public void LockThenUnlock()
    {
        var locked = MapXml(L.Replace("height=\"2\"", "height=\"2\" locked=\"1\"") + Group + M);
        Assert.Equal(locked, Edit(Original, "--lock", "L"));
        Assert.Equal(Original, Edit(locked, "--unlock", "L"));
        Assert.Equal(locked, Edit(locked, "--lock", "L"));
        Assert.Equal(Original, Edit(Original, "--unlock", "L"));
    }

    [Fact]
    public void SettingsGoWhereTiledPutsThemAndTheirDefaultsAreLeftOut()
    {
        var plain = MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0], " locked=\"1\" offsetx=\"4\"") + Group);
        var set = plain.Replace(" offsetx=\"4\"", " opacity=\"0.5\" tintcolor=\"#ff8000\" offsetx=\"4\" parallaxx=\"0.25\"");
        Assert.Equal(set, Edit(plain, "--set", "L", "--parallax", "0.25,1", "--tint", "#FF8000", "--opacity", ".5"));
        Assert.Equal(set, Edit(set, "--set", "L", "--opacity", "0.50"));
        Assert.Equal(plain, Edit(set, "--set", "L", "--opacity", "1", "--tint", "none", "--parallax", "1,1"));
        Assert.Equal(set.Replace("0.25", "2").Replace("#ff8000", "#80ff8000"), Edit(set, "--set", "L", "--parallax", "2,1", "--tint", "#80ff8000"));
    }

    [Fact]
    public void ObjectGroupsAreLayersToo()
    {
        var changed = Group.Replace("\"G\"", "\"G\" visible=\"0\" opacity=\"0.5\"");
        Assert.Equal(MapXml(L + changed + M), Edit(Edit(Original, "--set", "G", "--opacity", "0.5"), "--hide", "G"));
        Assert.Equal(MapXml(Group + L + M), Edit(Original, "--move", "G", "--below", "L"));
        Assert.Equal(MapXml(L + M), Edit(Original, "--remove", "G"));
        Assert.Equal(MapXml(L + M + " <objectgroup id=\"10\" name=\"New\"/>\r\n").Replace("nextlayerid=\"4\"", "nextlayerid=\"11\""),
            Edit(MapXml(L + M), "--add", "New", "--objects"));
        Assert.Equal(["L", "G", "New"], Names(Edit(MapXml(L + Group), "--add", "New", "--objects")));
    }

    [Fact]
    public void AddAboveALayer()
    {
        var edited = Edit(Original, "--add", "New", "--above", "L");
        Assert.Equal(Original.Replace("nextlayerid=\"4\"", "nextlayerid=\"11\""), Regex.Replace(edited, " <layer id=\"10\" name=\"New\" [\\s\\S]*?</layer>\r\n", ""));
        Assert.Equal(["L", "New", "G", "M"], Names(edited));
        Assert.Equal(new uint[6], Gids(Write(edited), "New"));
    }

    [Fact]
    public void AddGoesAboveTheTopmostLayer() => Assert.Equal(["L", "M", "New", "G"], Names(Edit(MapXml(L + M + Group), "--add", "New")));

    [Fact]
    public void SaysWhetherAnythingChanged()
    {
        var file = Write(Original);
        Assert.Equal("show L: already so, nothing changed", Cli.Run("layer", file, file, "--show", "L"));
        Assert.Equal("hide L: done", Cli.Run("layer", file, file, "--hide", "L"));
        Assert.Equal("hide L: already so, nothing changed", Cli.Run("layer", file, file, "--hide", "L"));
        Cli.Run("layer", file, file, "--set", "L", "--opacity", "0.5", "--tint", "#ff0000");
        Assert.Equal("set L: already so, nothing changed", Cli.Run("layer", file, file, "--set", "L", "--opacity", ".50", "--tint", "#FF0000", "--parallax", "1,1"));
    }

    static IEnumerable<string> Names(string map) => Regex.Matches(map, " name=\"(\\w+)\"").Select(m => m.Groups[1].Value);
}

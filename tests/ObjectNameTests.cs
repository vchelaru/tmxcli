using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class ObjectNameTests
{
    readonly string output = NewSmallPath();

    static string Map(string groupA, string groupB) => Write(MapXml(LayerXml("L", new uint[6])).Replace("</map>",
        $"<objectgroup id=\"2\" name=\"A\">{groupA}</objectgroup><objectgroup id=\"3\" name=\"B\">{groupB}</objectgroup></map>"));

    readonly string map = Map("""<object id="1" name="Door" x="0.5" y="0.5"/><object id="2" x="0.5" y="0.5"/>""", """<object id="3" name="Gate" x="0.5" y="0.5"/><object id="4" x="0.5" y="0.5"/><object id="5" name="Pic" gid="1" x="0.5" y="0.5"/>""");
    readonly string shared = Map("""<object id="1" name="Door" x="0" y="0"/>""", """<object id="3" name="Door" x="0" y="0"/><object id="4" name="Other" x="0" y="0"/>""");

    [Theory]
    [InlineData("add object 6: done\nnames that other objects have too: Door on object 1 in A", "--add", "point", "--group", "B", "--at", "1,1", "--name", "Door")]
    [InlineData("set object 3: done\nnames that other objects have too: Door on object 1 in A", "--set", "3", "--name", "Door")]
    [InlineData("copy object 6: done\nnames that other objects have too: Gate on object 3 in B", "--copy", "3", "--at", "1,1")]
    [InlineData("copy object 6: done", "--copy", "3", "--at", "1,1", "--name", "New")]
    [InlineData("set object 1: done", "--set", "1", "--at", "1,1", "--name", "Door")]
    [InlineData("set object 3: done", "--set", "3", "--name", "")]
    [InlineData("set object 3: done", "--set", "3", "--name", "door")]
    [InlineData("add object 6: done", "--add", "point", "--group", "A", "--at", "1,1")]
    public void AnObjectCanHaveTheNameOfAnotherAsInTiled(string said, params string[] options) => Assert.Equal(said, Cli.Run(["object", map, output, .. options]));

    [Fact]
    public void CopiedObjectsKeepTheirNames()
    {
        Assert.EndsWith("new objects: 6, 7, 8, 9, 10\nnames that other objects have too: Door on object 1 in A; Gate on object 3 in B; Pic on object 5 in B",
            Cli.Run("copy", map, output, "--layer", "L", "--box", "0,0,1,1", "--to", "1,0", "--objects"));
        Assert.Contains("id=\"6\" name=\"Door\"", Bytes(output));
    }

    [Fact]
    public void CopiesFromAnotherMapCanShareANameAmongThemselves()
    {
        string[] copy = ["--from", shared, "--layer", "L", "--box", "0,0,1,1", "--to", "0,0", "--objects"];
        var empty = Map("", "");
        Assert.EndsWith("names that other objects have too: Door on object 1 in A, object 2 in B", Cli.Run(["copy", empty, output, .. copy]));
        Assert.EndsWith("names that other objects have too: Door on object 1 in A, object 6 in A, object 7 in B", Cli.Run(["copy", map, output, .. copy]));
    }

    [Fact]
    public void InfoListsNamesUsedMoreThanOnce()
    {
        Assert.EndsWith("object names used more than once\n  Door on object 1 in A, object 3 in B", Cli.Run("info", shared));
        Assert.DoesNotContain("more than once", Cli.Run("info", map));
    }
}

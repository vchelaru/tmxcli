using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class ObjectNameTests
{
    readonly string output = NewSmallPath();

    static string Map(string groupA, string groupB) => Write(MapXml(LayerXml("L", new uint[6])).Replace("</map>",
        $"<objectgroup id=\"2\" name=\"A\">{groupA}</objectgroup><objectgroup id=\"3\" name=\"B\">{groupB}</objectgroup></map>"));

    readonly string map = Map("""<object id="1" name="Door" x="0" y="0"/><object id="2" x="0" y="0"/>""", """<object id="3" name="Gate" x="0" y="0"/><object id="4" x="0" y="0"/><object id="5" name="Pic" gid="1" x="0" y="0"/>""");
    readonly string broken = Map("""<object id="1" name="Door" x="0" y="0"/>""", """<object id="3" name="Door" x="0" y="0"/><object id="4" name="Other" x="0" y="0"/>""");

    void Refuses(string file, params string[] options)
    {
        Assert.Contains("two objects would share a name", Assert.Throws<CliError>(() => Cli.Run(["object", file, output, .. options])).Message);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void RefusesANameUsedInAnyGroupAndSaysWhere()
    {
        var error = Assert.Throws<CliError>(() => Cli.Run("object", map, output, "--add", "point", "--group", "B", "--at", "1,1", "--name", "Door"));
        Assert.Contains("Door on object 1 in A, object 6 in B", error.Message);
        Refuses(map, "--set", "3", "--name", "Door");
        Refuses(map, "--set", "4", "--prop", "Name=Door");
        var batch = Write("object --set 2 --name New\nobject --set 4 --name New", ".txt");
        Assert.StartsWith("line 2 failed", Assert.Throws<CliError>(() => Cli.Run("batch", map, output, "--file", batch)).Message);
    }

    [Theory]
    [InlineData("--set", "3", "--name", "")]
    [InlineData("--set", "3", "--name", "door")]
    [InlineData("--add", "point", "--group", "A", "--at", "1,1")]
    [InlineData("--set", "3", "--name", "Pic")]
    public void AllowsWhatTheGameLoads(params string[] options) => Assert.EndsWith("done", Cli.Run(["object", map, output, .. options]));

    [Fact]
    public void AMapThatAlreadyHasDuplicatesCanBeEditedAndFixed()
    {
        Assert.EndsWith("duplicate object names; the game crashes when it loads this map\n  Door on object 1 in A, object 3 in B", Cli.Run("info", broken));
        Refuses(broken, "--set", "4", "--name", "Door");
        Cli.Run("set", broken, output, "--layer", "L", "--at", "0,0", "--tile", "one:0");
        Cli.Run("object", output, output, "--set", "3", "--at", "2,2");
        Cli.Run("object", output, output, "--set", "3", "--name", "Fixed");
        Assert.DoesNotContain("duplicate", Cli.Run("info", output));
    }
}

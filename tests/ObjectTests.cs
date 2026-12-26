using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class ObjectTests
{
    const string Rectangle = "  <object id=\"2\" name=\"Box\" x=\"1\" y=\"2.5\" width=\"3\" height=\"4\"/>\r\n";
    const string Polygon = "  <object id=\"5\" class=\"Hill\" x=\"0\" y=\"0\" rotation=\"90\">\r\n   <properties>\r\n    <property name=\"B\" type=\"float\" value=\"1\"/>\r\n   </properties>\r\n   <polygon points=\"0,0 1,0 1,1\"/>\r\n  </object>\r\n";
    static readonly string Original = Map(Rectangle + Polygon);

    static string Map(string objects, string next = "6") => MapXml(
        objects == "" ? " <objectgroup id=\"1\" name=\"G\"/>\r\n" : $" <objectgroup id=\"1\" name=\"G\">\r\n{objects} </objectgroup>\r\n")
        .Replace("nextlayerid=\"4\"", $"nextlayerid=\"4\" nextobjectid=\"{next}\"");

    static string Edit(string map, params string[] args)
    {
        var output = NewSmallPath();
        Cli.Run(["object", Write(map), output, .. args]);
        return Bytes(output);
    }

    [Fact]
    public void ListsEveryKind()
    {
        var map = Write(MapXml(" <objectgroup id=\"1\" name=\"G\">\r\n" + Rectangle + Polygon + "<object id=\"6\" type=\"Spawn\" x=\"1\" y=\"1\" visible=\"0\"><point/></object><object id=\"7\" gid=\"1\" x=\"0\" y=\"0\"/></objectgroup><objectgroup id=\"2\" name=\"Other\"/>"));
        Assert.Equal(string.Join("\n",
            "G 4 objects",
            "  2 rectangle name=Box at 1,2.5 size 3,4",
            "  5 polygon type=Hill at 0,0 points 0,0 1,0 1,1 rotation 90",
            "    B = 1 (float)",
            "  6 point type=Spawn at 1,1 hidden",
            "  7 tile one:0 (Solid) at 0,0 cell 0,-1",
            "Other 0 objects"), Cli.Run("objects", map));
        Assert.Equal("Other 0 objects", Cli.Run("objects", map, "--group", "Other"));
        Assert.Equal("no object groups", Cli.Run("objects", SmallMap("L", new uint[6])));
    }

    [Fact]
    public void AddThenRemove()
    {
        var added = Edit(Original, "--add", "rectangle", "--group", "G", "--at", "1.5,-2", "--size", "3,0", "--name", "a\"b");
        Assert.Equal(Map(Rectangle + Polygon + "  <object id=\"6\" name=\"a&quot;b\" x=\"1.5\" y=\"-2\" width=\"3\"/>\r\n", "7"), added);
        Assert.Equal(Map(Rectangle + Polygon, "7"), Edit(added, "--remove", "6"));

        var first = Edit(Map("", "1"), "--add", "point", "--group", "G", "--at", "0,0");
        Assert.Equal(Map("  <object id=\"1\" x=\"0\" y=\"0\">\r\n   <point/>\r\n  </object>\r\n", "2"), first);
        Assert.Equal(Map("", "2"), Edit(first, "--remove", "1"));
    }

    [Fact]
    public void ATileObjectStandsInItsCell()
    {
        const string tile = "  <object id=\"6\" gid=\"3\" x=\"4\" y=\"4\" width=\"2\" height=\"2\"/>\r\n";
        var added = Edit(Original, "--add", "tile", "--tile", "one:2", "--group", "G", "--cell", "2,1");
        Assert.Equal(Map(Rectangle + Polygon + tile, "7"), added);
        Assert.Contains("6 tile one:2 (Door) at 4,4 cell 2,1 size 2,2", Cli.Run("objects", Write(added)));
        Assert.Equal(added.Replace("x=\"4\" y=\"4\"", "x=\"2\" y=\"2\""), Edit(added, "--set", "6", "--cell", "1,0"));
        // Other shapes start at the top left corner of the cell, and a point is in its middle.
        Assert.Equal(Original.Replace("x=\"1\" y=\"2.5\"", "x=\"4\" y=\"2\""), Edit(Original, "--set", "2", "--cell", "2,1"));
        Assert.Contains("x=\"5\" y=\"3\">", Edit(Original, "--add", "point", "--group", "G", "--cell", "2,1"));
    }

    [Fact]
    public void CopiesAnObjectWithAllItHasButItsName()
    {
        const string enemy = "  <object id=\"3\" name=\"Bob\" gid=\"2147483650\" x=\"0\" y=\"2\" width=\"2\" height=\"2\">\r\n   <properties>\r\n    <property name=\"Hp\" type=\"int\" value=\"5\"/>\r\n   </properties>\r\n  </object>\r\n";
        var copy = enemy.Replace("id=\"3\" name=\"Bob\"", "id=\"6\"").Replace("x=\"0\" y=\"2\"", "x=\"4\" y=\"4\"");
        Assert.Equal(Map(enemy + Rectangle + copy, "7"), Edit(Map(enemy + Rectangle), "--copy", "3", "--cell", "2,1"));
        Assert.Equal(Map(enemy + copy.Replace("id=\"6\"", "id=\"6\" name=\"Al\"").Replace("\"5\"", "\"9\""), "7"), Edit(Map(enemy), "--copy", "3", "--cell", "2,1", "--name", "Al", "--prop", "Hp=9"));
        var two = Map(enemy).Replace("</map>", " <objectgroup id=\"2\" name=\"H\"/>\r\n</map>");
        Assert.EndsWith($" <objectgroup id=\"2\" name=\"H\">\r\n{copy} </objectgroup>\r\n</map>\r\n", Edit(two, "--copy", "3", "--cell", "2,1", "--group", "H"));
    }

    [Fact]
    public void AddTakesAnIdPastTheUsedOnesWhenTheMapsCounterIsBehind() =>
        Assert.Contains("nextobjectid=\"7\"", Edit(Map(Rectangle + Polygon, "1"), "--add", "point", "--group", "G", "--at", "0,0"));

    [Fact]
    public void AddWritesPropertiesSortedAndBeforeThePoints() => Assert.EndsWith(string.Join("\r\n",
            "  <object id=\"6\" class=\"Hill\" x=\"0\" y=\"0\">",
            "   <properties>",
            "    <property name=\"A\" value=\"x=1\"/>",
            "    <property name=\"B\" type=\"bool\" value=\"true\"/>",
            "   </properties>",
            "   <polyline points=\"0,0 0.5,1\"/>",
            "  </object>",
            " </objectgroup>", "</map>", ""),
        Edit(Original, "--add", "polyline", "--group", "G", "--at", "0,0", "--points", "0,0 .5,1", "--type", "Hill", "--prop", "B:bool=true", "--prop", "A=x=1"));

    [Theory]
    [InlineData("1.9", "class"), InlineData("1.10", "type"), InlineData("1.8", "type")]
    public void ANewTypeUsesTheAttributeOfTheMapsVersion(string version, string attribute) =>
        Assert.Contains($"<object id=\"2\" name=\"Box\" {attribute}=\"T\" x=", Edit(Map(Rectangle).Replace("<map ", $"<map version=\"{version}\" "), "--set", "2", "--type", "T"));

    [Fact]
    public void SetChangesOnlyWhatIsAsked()
    {
        Assert.Equal(Original.Replace("x=\"1\" y=\"2.5\" width=\"3\"", "x=\"7\" y=\"2.5\" width=\"8\""), Edit(Original, "--set", "2", "--at", "7,2.5", "--size", "8,4"));
        Assert.Equal(Original.Replace(" name=\"Box\"", "").Replace(" width=\"3\" height=\"4\"", ""), Edit(Original, "--set", "2", "--name", "", "--size", "0,0"));
        Assert.Equal(Original.Replace("Hill", "T").Replace("0,0 1,0 1,1", "0,0 2,0 2,2"), Edit(Original, "--set", "5", "--type", "T", "--points", "0,0 2,0 2,2"));
        Assert.Equal(Original, Edit(Original, "--set", "5", "--at", "0,0", "--type", "Hill", "--prop", "B=1"));
    }

    [Fact]
    public void SetAndRemoveProperties()
    {
        const string a = "    <property name=\"A\" value=\"1\"/>\r\n", b = "    <property name=\"B\" type=\"float\" value=\"1\"/>\r\n", c = "    <property name=\"C\" type=\"int\" value=\"3\"/>\r\n";
        var three = Original.Replace(b, a + b + c);
        Assert.Equal(three, Edit(Original, "--set", "5", "--prop", "C:int=3", "--prop", "A=1"));
        Assert.Equal(Original, Edit(three, "--set", "5", "--remove-prop", "A", "--remove-prop", "C"));
        Assert.Equal(Original.Replace(b, b.Replace("\"1\"", "\"2.5\"")), Edit(Original, "--set", "5", "--prop", "B=2.5"));
        Assert.Equal(Original.Replace(b, b.Replace(" type=\"float\"", "")), Edit(Original, "--set", "5", "--prop", "B:string=1"));
        Assert.Equal(Original.Replace("   <properties>\r\n" + b + "   </properties>\r\n", ""), Edit(Original, "--set", "5", "--remove-prop", "B"));

        // An object without children opens for its first property and closes after its last.
        var withProperty = Edit(Original, "--set", "2", "--prop", "A=1");
        Assert.Contains("height=\"4\">\r\n   <properties>\r\n" + a + "   </properties>\r\n  </object>\r\n", withProperty);
        Assert.Equal(Original, Edit(withProperty, "--set", "2", "--remove-prop", "A"));
    }

    [Fact]
    public void APropertyWrittenAsTextStaysText()
    {
        var map = Original.Replace(" type=\"float\" value=\"1\"/>", ">line 1\nline 2</property>");
        Assert.Contains("B\">a &amp; b</property>", Edit(map, "--set", "5", "--prop", "B=a & b"));
        var file = Write(map);
        Assert.Equal("set object 5: already so, nothing changed", Cli.Run("object", file, file, "--set", "5", "--prop", "B=line 1\nline 2"));
    }

    [Fact]
    public void ALineBreakInAValueSurvives()
    {
        var file = Write(Original);
        Cli.Run("object", file, file, "--set", "2", "--prop", "A=1\n2");
        Assert.Contains("value=\"1&#10;2\"", Bytes(file));
        Assert.Contains("A = 1\n2", Cli.Run("objects", file));
    }
}

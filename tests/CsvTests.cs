using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>Maps whose tile layers are stored as CSV. Edits are compared with whole files written by hand.</summary>
public class CsvTests
{
    // 8 flipped H, and 6 flipped V and D. The same cells as CellEditTests' map.
    const string Rows = "1,5,2147483656,\r\n0,1610612742,3";
    static readonly uint[] Gids = [1, 5, 8 | H, 0, 6 | V | D, 3];
    static readonly string Csv = MapXml(CsvLayerXml("L", Rows));
    readonly string output = NewSmallPath();

    string Edit(string map, params string[] args)
    {
        Cli.Run([args[0], Write(map), output, .. args[1..]]);
        return Bytes(output);
    }

    static void Refuses(string message, params string[] args) => Assert.Contains(message, Assert.Throws<CliError>(() => Cli.Run(args)).Message);

    [Fact]
    public void ReadsTheSameCellsAsGzip()
    {
        var (csv, gzip) = (Write(Csv), SmallMap("L", Gids));
        Assert.Equal("all cells are the same", Cli.Run("diff", csv, gzip));
        Assert.StartsWith("the collision is the same\n", Cli.Run("diff", csv, gzip, "--box", "0,0,3,2", "--collision"));
        foreach (var command in new[] { "info", "find --type Door", "tiles --layer L --box 0,0,3,2" })
        {
            var (name, options) = (command.Split(' ')[0], command.Split(' ')[1..]);
            Assert.Equal(Cli.Run([name, gzip, .. options]), Cli.Run([name, csv, .. options]));
        }
        var (a, b) = (NewSmallPath(".png"), NewSmallPath(".png"));
        Cli.Run("render", csv, a);
        Cli.Run("render", gzip, b);
        Assert.Equal(ReadPng(b).Data, ReadPng(a).Data);
    }

    [Fact]
    public void SetChangesOnlyTheTextOfItsCells()
    {
        Assert.Equal(Csv.Replace("0,1610612742,3", "0,3758096390,3"), Edit(Csv, "set", "--layer", "L", "--at", "1,1", "--tile", "two:1", "--flip", "HVD"));
        Assert.Equal(Csv.Replace("1,5,2147483656,", "0,0,2147483656,"), Edit(Csv, "set", "--layer", "L", "--box", "0,0,2,1", "--clear"));
        Assert.Equal(Csv.Replace(",3\r\n", ",0\r\n"), Edit(Csv, "set", "--layer", "L", "--at", "2,1", "--clear"));
    }

    [Theory]
    [InlineData("1,5,2147483656,\n0,1610612742,3"), InlineData("1,5,2147483656,0,1610612742,3"), InlineData("   1, 5, 2147483656,\r\n   0, 1610612742, 3  ")]
    public void OtherLayoutsAreKept(string rows)
    {
        var map = MapXml(CsvLayerXml("L", rows));
        Assert.Equal(map, Edit(map, "copy", "--layer", "L", "--box", "0,0,3,2", "--to", "0,0"));
        Assert.Equal(MapXml(CsvLayerXml("L", rows.Replace("1610612742", "4"))), Edit(map, "set", "--layer", "L", "--at", "1,1", "--tile", "one:3"));
    }

    [Fact]
    public void LfFilesStayLf()
    {
        var map = Csv.Replace("\r\n", "\n");
        Assert.Equal(map.Replace("0,1610612742", "2,1610612742"), Edit(map, "set", "--layer", "L", "--at", "0,1", "--tile", "one:1"));
        Assert.DoesNotContain("\r", Edit(map, "resize", "--size", "4,3"));
        Assert.DoesNotContain("\r", Edit(map, "layer", "--add", "New"));
    }

    [Fact]
    public void CopyMirrored() =>
        Assert.Equal(MapXml(CsvLayerXml("L", "8,2147483653,2147483649,\r\n2147483651,3758096390,0")), Edit(Csv, "copy", "--layer", "L", "--box", "0,0,3,2", "--to", "0,0", "--mirror", "h"));

    [Fact]
    public void CopyBetweenFormatsKeepsTheTargetsFormat()
    {
        var (csv, gzip) = (Write(Csv), SmallMap("L", Gids));
        Cli.Run("copy", SmallMap("L", new uint[6]), output, "--from", csv, "--layer", "L", "--box", "0,0,3,2", "--to", "0,0");
        Assert.Contains("compression=\"gzip\"", Bytes(output));
        Assert.Equal(Gids, TestFiles.Gids(output, "L"));
        Assert.Equal(Csv, Edit(MapXml(CsvLayerXml("L", "0,0,0,\r\n0,0,0")), "copy", "--from", gzip, "--layer", "L", "--box", "0,0,3,2", "--to", "0,0"));
    }

    [Theory]
    [InlineData("4,3", "top-left", "1,5,2147483656,0,\r\n0,1610612742,3,0,\r\n0,0,0,0"), InlineData("3,3", "top-left", "1,5,2147483656,\r\n0,1610612742,3,\r\n0,0,0")]
    [InlineData("4,3", "bottom-right", "0,0,0,0,\r\n0,1,5,2147483656,\r\n0,0,1610612742,3"), InlineData("2,1", "top-left", "1,5")]
    public void Resize(string size, string anchor, string rows)
    {
        var (width, height) = (size[0], size[2]);
        var expected = MapXml(CsvLayerXml("L", rows)).Replace("width=\"3\" height=\"2\"", $"width=\"{width}\" height=\"{height}\"");
        Assert.Equal(expected, Edit(Csv, "resize", "--size", size, "--anchor", anchor, "--crop"));
    }

    [Fact]
    public void AddWritesTheFormatOfTheTopmostTileLayer()
    {
        var added = CsvLayerXml("New", "0,0,0,\r\n0,0,0", id: 4);
        Assert.Equal(MapXml(CsvLayerXml("L", Rows) + added).Replace("nextlayerid=\"4\"", "nextlayerid=\"5\""), Edit(Csv, "layer", "--add", "New"));

        var gzip = LayerXml("G", new uint[6], id: 2);
        Assert.Contains(added, Edit(MapXml(gzip + CsvLayerXml("L", Rows)), "layer", "--add", "New", "--below", "G"));
        Assert.Equal(new uint[6], TestFiles.Gids(Write(Edit(MapXml(CsvLayerXml("L", Rows) + gzip), "layer", "--add", "New")), "New"));
        Assert.Equal(new uint[6], TestFiles.Gids(Write(Edit(MapXml(""), "layer", "--add", "New")), "New"));
    }

    [Fact]
    public void ABatchWritesTheSameBytesAsTheCommandsOneByOne()
    {
        string[] commands = ["layer --add New", "copy --layer L --to-layer New --box 0,0,2,2 --to 1,0", "resize --size 5,4", "set --layer New --at 4,3 --type Door", "layer --move New --below L"];
        var (one, batch) = (Write(Csv), Write(Csv));
        foreach (var c in commands) Cli.Run([c.Split(' ')[0], one, one, .. c.Split(' ')[1..]]);
        Cli.Run("batch", batch, batch, "--file", Write(string.Join("\r\n", commands), ".txt"));
        Assert.Equal(Bytes(one), Bytes(batch));
        Assert.Contains("\r\n0,1,5,0,0,\r\n0,0,1610612742,0,0,\r\n0,0,0,0,0,\r\n0,0,0,0,3\r\n</data>", Bytes(one));
    }

    [Theory]
    [InlineData("1,2,3,\r\n4,5", "layer L holds 5 cells, expected 6"), InlineData("1,2,3,\r\n4,5,6,7", "layer L holds 7 cells, expected 6")]
    [InlineData("1,2,3,\r\n4,5,6,", "layer L has damaged tile data: expected a tile number, found \"\""), InlineData("", "layer L has damaged")]
    [InlineData("1,2,3,\r\n4,x,6", "layer L has damaged tile data: expected a tile number, found \"x\""), InlineData("1,2,3,\r\n4,-5,6", "found \"-5\"")]
    [InlineData("1,2,3,\r\n4,4294967296,6", "found \"4294967296\""), InlineData("1,2,3\r\n4,5,6", "layer L has damaged")]
    public void DamagedCellsAreRefusedAndNothingIsWritten(string rows, string message)
    {
        Refuses(message, "set", Write(MapXml(CsvLayerXml("L", rows))), output, "--layer", "L", "--at", "0,0", "--clear");
        Assert.False(File.Exists(output));
    }

    [Theory]
    [InlineData(true), InlineData(false)]
    public void AcceptsAnElementAfterTheTileDataAndKeepsIt(bool isCsv)
    {
        // FlatRedBall 1's tools write the number of cells there.
        const string length = "\r\n<length>6</length></data>";
        var map = Write((isCsv ? Bytes(Write(Csv)) : Bytes(SmallMap("L", Gids))).Replace("</data>", length));
        Assert.Equal("all cells are the same", Cli.Run("diff", map, SmallMap("L", Gids)));
        var output = NewSmallPath();
        Cli.Run("set", map, output, "--layer", "L", "--at", "0,0", "--tile", "two:3");
        Assert.Contains(length, Bytes(output));
        Assert.Contains("two:3", Cli.Run("tiles", output, "--layer", "L", "--at", "0,0"));
        Cli.Run("resize", map, output, "--size", "4,2");
        Assert.Contains("<length>8</length>", Bytes(output));
        Assert.StartsWith("map 4x2 cells", Cli.Run("info", output));
    }
}

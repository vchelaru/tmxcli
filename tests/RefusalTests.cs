using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class RefusalTests
{
    static readonly uint[] Empty = new uint[6];
    readonly string map = SmallMap("L", 1, 5, 8 | H, 0, 6 | V | D, 3);
    readonly string output = NewSmallPath();

    static void Refuses(string message, params string[] args) => Assert.Contains(message, Assert.Throws<CliError>(() => Cli.Run(args)).Message);

    [Fact]
    public void AnAmbiguousType() => Refuses("2 tiles have type Solid; pass one with --tile:\n  one:0 used 1 times in this map\n  one:1 used 0 times in this map",
        "set", map, output, "--layer", "L", "--at", "0,0", "--type", "Solid");

    [Fact]
    public void AnUnknownType() => Refuses("Types: Door, Solid", "set", map, output, "--layer", "L", "--at", "0,0", "--type", "Nope");

    [Fact]
    public void ATileIdPastTheEnd() => Refuses("out of range", "set", map, output, "--layer", "L", "--at", "0,0", "--tile", "one:4");

    [Theory]
    [InlineData("2,0,2,1"), InlineData("0,1,1,2"), InlineData("-1,0,1,1"), InlineData("0,-1,1,1")]
    public void ABoxOutsideTheMap(string box) => Refuses("outside the 3x2 map", "set", map, output, "--layer", "L", "--box", box, "--clear");

    [Theory]
    [InlineData("-1,0"), InlineData("0,-1"), InlineData("3,0"), InlineData("0,2")]
    public void ACellOutsideTheMap(string at) => Refuses("outside the 3x2 map", "tiles", map, "--layer", "L", "--at", at);

    [Fact]
    public void ACopyPastTheEdge() => Refuses("outside the 3x2 map", "copy", map, output, "--layer", "L", "--box", "0,0,2,1", "--to", "2,0");

    [Fact]
    public void ACopyWhoseTilesetTheTargetLacks() => Refuses("doesn't use tileset two",
        "copy", Write(MapXml(LayerXml("L", Empty), tilesets: "one")), output, "--from", map, "--layer", "L", "--box", "1,0,1,1", "--to", "0,0");

    [Fact]
    public void ADuplicateLayerName() => Refuses("2 layers are named L; rename one in Tiled first:\n  layer 1 of 2 in file order, id 1\n  layer 2 of 2 in file order, id 7",
        "tiles", Write(MapXml(LayerXml("L", Empty) + LayerXml("L", Empty, id: 7))), "--layer", "L");

    [Fact]
    public void AnUnknownLayer() => Refuses("Layers: L", "tiles", map, "--layer", "X");

    [Theory]
    [InlineData("--rename", "L", "--name", "L"), InlineData("--add", "L")]
    public void ATakenLayerName(params string[] args) => Refuses("already has a layer", ["layer", map, output, .. args]);

    [Fact]
    public void AnUnknownOption() => Refuses("unknown option --layr", "info", map, "--layr", "L");

    [Fact]
    public void AnUnknownCommand() => Refuses("unknown command: paint", "paint", map);

    [Fact]
    public void AnOutputFolderWhereTilesetsDontResolve() => Refuses("would not resolve",
        "set", map, Path.Combine(FolderWithoutTilesets, "x.tmx"), "--layer", "L", "--at", "0,0", "--clear");

    [Fact]
    public void AnOutputThatIsntATmx() => Refuses("must be a .tmx", "set", map, NewSmallPath(".tsx"), "--layer", "L", "--at", "0,0", "--clear");

    [Fact]
    public void MapsOfDifferentSizesInDiff() => Refuses("differ in size", "diff", map, Level("Level6Map"));

    [Fact]
    public void MalformedXml() => Refuses("malformed XML", "info", Write("<map><layer></map>"));

    [Theory]
    [InlineData("isometric", "0", "only orthogonal"), InlineData("orthogonal", "1", "infinite maps")]
    public void OtherKindsOfMap(string orientation, string infinite, string message) =>
        Refuses(message, "info", Write(MapXml("", "", $"orientation=\"{orientation}\" infinite=\"{infinite}\"")));

    [Fact]
    public void GroupLayers() => Refuses("<group>", "info", Write(MapXml(" <group id=\"1\"/>\r\n")));

    [Fact]
    public void OtherEncodings() => Refuses("stored as csv",
        "info", Write(MapXml(LayerXml("L", Empty).Replace("encoding=\"base64\" compression=\"gzip\"", "encoding=\"csv\""))));

    [Theory]
    [InlineData(" tintcolor=\"#ff0000\"", "tinted"), InlineData(" offsetx=\"4\"", "pixel offset")]
    public void RenderingATintOrOffset(string attribute, string message) =>
        Refuses(message, "render", Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0], attribute))), NewSmallPath(".png"));
}

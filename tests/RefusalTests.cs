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
    public void AnAmbiguousType() => Refuses("2 tiles have type Solid; pass one with --tile:\n  one:0 used 1 times in this map\n  one:1 used 1 times in this map",
        "set", SmallMap("L", 1, 2, 0, 0, 0, 0), output, "--layer", "L", "--at", "0,0", "--type", "Solid");

    [Fact]
    public void AnAmbiguousTypeOfWhichTheMapUsesOne() => Refuses("2 tiles have type Solid; pass one with --tile:\n  one:0 used 1 times in this map\n  one:1 used 0 times in this map",
        "set", SmallMap("L", 1, 0, 0, 0, 0, 0), output, "--layer", "L", "--at", "0,0", "--type", "Solid");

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
    public void AnUnknownMirrorDirection() => Refuses("--mirror must be h or v", "copy", map, output, "--layer", "L", "--box", "0,0,1,1", "--to", "0,0", "--mirror", "x");

    [Fact]
    public void ACopyWhoseTilesetTheTargetLacks() => Refuses("doesn't use tileset two",
        "copy", Write(MapXml(LayerXml("L", Empty), tilesets: "one")), output, "--from", map, "--layer", "L", "--box", "1,0,1,1", "--to", "0,0");

    [Fact]
    public void ADuplicateLayerName() => Refuses("2 layers are named L; rename one in Tiled first:\n  layer 1 of 2 in file order, id 1\n  layer 2 of 2 in file order, id 7",
        "tiles", Write(MapXml(LayerXml("L", Empty) + LayerXml("L", Empty, id: 7))), "--layer", "L");

    [Fact]
    public void AnUnknownLayer() => Refuses("Layers: L", "tiles", map, "--layer", "X");

    [Theory]
    [InlineData("--rename", "L", "--name", "G"), InlineData("--add", "L"), InlineData("--add", "G", "--objects")]
    public void ATakenLayerName(params string[] args) =>
        Refuses("already has a layer", ["layer", Write(MapXml(LayerXml("L", Empty) + " <objectgroup id=\"2\" name=\"G\"/>\r\n")), output, .. args]);

    [Fact]
    public void AnUnknownOption() => Refuses("unknown option --layr", "info", map, "--layr", "L");

    [Fact]
    public void AnUnknownCommand() => Refuses("unknown command: scribble", "scribble", map);

    [Fact]
    public void AnOutputFolderWhereTilesetsDontResolve() => Refuses("would not resolve",
        "set", map, Path.Combine(FolderWithoutTilesets, "x.tmx"), "--layer", "L", "--at", "0,0", "--clear");

    [Fact]
    public void AnOutputThatIsntATmx() => Refuses("must be a .tmx", "set", map, NewSmallPath(".tsx"), "--layer", "L", "--at", "0,0", "--clear");

    [Fact]
    public void MalformedXml() => Refuses("malformed XML", "info", Write("<map><layer></map>"));

    [Theory]
    [InlineData("isometric", "0", "only orthogonal"), InlineData("orthogonal", "1", "infinite maps")]
    public void OtherKindsOfMap(string orientation, string infinite, string message) =>
        Refuses(message, "info", Write(MapXml("", "", $"orientation=\"{orientation}\" infinite=\"{infinite}\"")));

    [Fact]
    public void GroupLayers() => Refuses("<group>", "info", Write(MapXml(" <group id=\"1\"/>\r\n")));

    [Theory]
    [InlineData("xml", ""), InlineData("base64", " encoding=\"base64\""), InlineData("base64+zlib", " encoding=\"base64\" compression=\"zlib\"")]
    public void OtherEncodings(string name, string attributes) => Refuses($"layer L is stored as {name}; only csv and base64+gzip are supported",
        "info", Write(MapXml(LayerXml("L", Empty).Replace(" encoding=\"base64\" compression=\"gzip\"", attributes))));

    [Theory]
    [InlineData("needs --group", "--add", "point", "--at", "1,1"), InlineData("--add needs a place", "--add", "point", "--group", "G")]
    [InlineData("takes one of", "--add", "circle", "--group", "G", "--at", "1,1"), InlineData("needs --points", "--add", "polygon", "--group", "G", "--at", "1,1")]
    [InlineData("at least 3 points", "--add", "polygon", "--group", "G", "--at", "1,1", "--points", "0,0 1,1"), InlineData("doesn't apply to a point", "--add", "point", "--group", "G", "--at", "1,1", "--size", "2,2")]
    [InlineData("--points doesn't apply", "--add", "point", "--group", "G", "--at", "1,1", "--points", "0,0 1,1"), InlineData("no object group named X", "--add", "point", "--group", "X", "--at", "1,1")]
    [InlineData("no object has id 9", "--remove", "9"), InlineData("2 objects have id 8", "--remove", "8"), InlineData("doesn't apply to --remove", "--remove", "1", "--at", "1,1")]
    [InlineData("something to change", "--set", "1"), InlineData("has no size", "--set", "1", "--size", "1,1"), InlineData("has no points", "--set", "2", "--points", "0,0 1,1")]
    [InlineData("template", "--set", "3", "--at", "1,1"), InlineData("custom type", "--set", "2", "--prop", "E=1"), InlineData("not a value for the int", "--set", "2", "--prop", "N=x")]
    [InlineData("not a value for the bool", "--set", "2", "--prop", "B:bool=yes"), InlineData("given twice", "--set", "2", "--prop", "N=1", "--remove-prop", "N"), InlineData("<name>=<value>", "--set", "2", "--prop", "N")]
    [InlineData("needs --tile", "--add", "tile", "--group", "G", "--cell", "0,0"), InlineData("--tile doesn't apply", "--add", "point", "--group", "G", "--cell", "0,0", "--tile", "one:1")]
    [InlineData("--copy needs a place", "--copy", "1"), InlineData("not both", "--set", "1", "--at", "1,1", "--cell", "0,0"), InlineData("outside the 3x2 map", "--set", "1", "--cell", "3,0")]
    [InlineData("can't be negative", "--set", "2", "--size", "-1,1"), InlineData("two numbers", "--set", "2", "--at", "1")]
    public void ObjectEditsThatMakeNoSense(string message, params string[] args) => Refuses(message, ["object", Write(MapXml("", "", """
        orientation="orthogonal" infinite="0"
        """).Replace("</map>", """
        <objectgroup id="1" name="G"><object id="1" x="0" y="0"><point/></object>
        <object id="2" x="0" y="0"><properties><property name="E" propertytype="Kind" value="a"/><property name="N" type="int" value="1"/></properties></object>
        <object id="3" template="a.tx"/><object id="8" x="0" y="0"/><object id="8" x="0" y="0"/></objectgroup></map>
        """)), output, .. args]);

    [Theory]
    [InlineData("--size", "0,2", "at least 1"), InlineData("--size", "3", "x,y"), InlineData("--anchor", "north", "takes one of")]
    public void AResizeThatMakesNoSense(string option, string value, string message) =>
        Refuses(message, option == "--size" ? ["resize", map, output, option, value] : ["resize", map, output, "--size", "4,4", option, value]);

    [Theory]
    [InlineData("--id or --box is required", "--type", "A"), InlineData("from 0 to 3", "--id", "4", "--type", "A"), InlineData("give --type", "--id", "0")]
    [InlineData("0 or more", "--id", "0", "--probability", "-1"), InlineData("aecli", "--id", "0", "--prop", "Name=x"), InlineData("aecli", "--id", "0", "--remove-prop", "ParentId")]
    public void TileEditsThatMakeNoSense(string message, params string[] args) => Refuses(message, ["tile", SmallTileset, NewSmallPath(".tsx"), .. args]);

    [Fact]
    public void ATilesetWhoseImageWouldNotResolve() =>
        Refuses("its image path art.png would not resolve", "tile", SmallTileset, Path.Combine(FolderWithoutTilesets, "x.tsx"), "--id", "0", "--type", "A");

    [Fact]
    public void AMapWhereATilesetBelongs() => Refuses("not a .tsx tileset", "tileset", map);

    [Fact]
    public void RenderingAnOffset() => Refuses("pixel offset", "render", Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0], " offsetx=\"4\""))), NewSmallPath(".png"));

    [Theory]
    [InlineData("--opacity", "1.1", "0 to 1"), InlineData("--opacity", "-0.1", "0 to 1"), InlineData("--opacity", "0,5", "0 to 1")]
    [InlineData("--tint", "red", "#rrggbb"), InlineData("--tint", "#fff", "#rrggbb"), InlineData("--parallax", "1", "two numbers")]
    public void ALayerSettingThatIsntOne(string option, string value, string message) => Refuses(message, "layer", map, output, "--set", "L", option, value);

    [Theory]
    [InlineData("--set needs", "--set", "L"), InlineData("don't apply to --show", "--show", "L", "--opacity", "1"), InlineData("--objects doesn't apply", "--show", "L", "--objects")]
    public void LayerOptionsThatDontGoTogether(string message, params string[] args) => Refuses(message, ["layer", map, output, .. args]);
}

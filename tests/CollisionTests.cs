using StbImageSharp;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class CollisionTests
{
    // Like StandardTileset: 0 is a full square, 1 slopes down to the right, 2 has a type but no shape while its type has shapes elsewhere,
    // 3 has a type without any shapes. The gids are one higher. Tileset two's gids start at 5, and its tiles have no collision.
    static readonly string Shapes = Path.GetFileNameWithoutExtension(Write("""
        <tileset name="x" tilewidth="2" tileheight="2" tilecount="4" columns="2"><image source="art.png" width="4" height="4"/>
        <tile id="0" type="SolidCollision"><objectgroup><object id="0" x="0" y="0" width="2" height="2"/></objectgroup></tile>
        <tile id="1" type="SolidCollision"><objectgroup><object id="0" x="0" y="0"><polygon points="0,0 2,1 2,2 0,2"/></object></objectgroup></tile>
        <tile id="2" type="SolidCollision"/><tile id="3" type="PitCollision"/></tileset>
        """, ".tsx"));

    readonly string png = NewSmallPath(".png");

    // The layers are hidden, so only collision shows.
    static string Map(params (string Name, uint[] Gids)[] layers) =>
        Write(MapXml(string.Concat(layers.Select((l, i) => LayerXml(l.Name, l.Gids, " visible=\"0\"", i + 1))), tilesets: $"{Shapes} two"));

    ImageResult Render(string map, params string[] options)
    {
        Cli.Run(["render", map, png, "--collision", .. options]);
        return ReadPng(png);
    }

    /// <summary>"#" for red, "p" for another color and "." for nothing, at a place in map pixels.</summary>
    static char At(ImageResult image, int scale, double x, double y)
    {
        var p = image.Data.AsSpan(((int)(y * scale) * image.Width + (int)(x * scale)) * 4, 4);
        // With a key the picture is opaque, and its background is 40,40,48.
        return p[3] == 0 || (p[0], p[1], p[2]) == (40, 40, 48) ? '.' : p[1] < 50 ? '#' : 'p';
    }

    static string Cells(ImageResult image) => string.Concat(Enumerable.Range(0, 6).Select(i => At(image, 1, i % 3 * 2 + 0.5, i / 3 * 2 + 1.5)));

    [Theory]
    // The slope leaves the top right open: these are the open ones among the 12 places tried.
    [InlineData(0, "1.5,0.3 1.7,0.5 1,0.3")]
    [InlineData(H, "0.5,0.3 0.3,0.5 1,0.3")]
    [InlineData(V, "1.5,1.7 1.7,1.5 1,1.7")]
    [InlineData(H | V, "0.5,1.7 0.3,1.5 1,1.7")]
    [InlineData(D, "0.3,1.5 0.5,1.7 0.3,1")]
    [InlineData(D | H, "1.7,1.5 1.5,1.7 1.7,1")]
    [InlineData(D | V, "0.3,0.5 0.5,0.3 0.3,1")]
    [InlineData(D | H | V, "1.7,0.5 1.5,0.3 1.7,1")]
    public void FlipsShapesWithTheirTiles(uint flips, string open)
    {
        // Cell 1,1.
        var image = Render(Map(("L", [0, 0, 0, 0, 2 | flips, 0])), "--scale", "8");
        string[] places = ["1.5,0.3", "0.5,0.3", "1.5,1.7", "0.5,1.7", "0.3,1.5", "1.7,1.5", "0.3,0.5", "1.7,0.5", "1,0.3", "1,1.7", "0.3,1", "1.7,1"];
        Assert.Equal(open.Split(' ').Order(), places.Where(p => Num.ParsePair(p) is var (x, y) && At(image, 8, 2 + x, 2 + y) == '.').Order());
    }

    [Fact]
    public void ATypeWithoutShapesFillsItsCellsAndATileMissingItsTypesShapeHasNone()
    {
        var map = Map(("L", [1, 3, 4, 0, 1, 0]));
        Assert.Equal("#.p.#.", Cells(Render(map)));
        Assert.EndsWith("\ncollision: SolidCollision #ff0000, PitCollision #ffffff", Cli.Run("render", map, png, "--collision"));
    }

    [Theory]
    // Room has collision in cells 0 and 3, and a tile without any in cell 1.
    [InlineData("", "####..")]
    [InlineData("-Room", "###...")]
    [InlineData("=Room", "#.##..")]
    [InlineData("-Base", "#..#..")]
    [InlineData("=Room =Base", "####..")]
    [InlineData("=Room -Base +Base", "####..")]
    public void AnEqualsLayerReplacesTheCellsItCovers(string changes, string cells)
    {
        var map = Map(("Room", [1, 5, 0, 1, 0, 0]), ("Base", [1, 1, 1, 0, 0, 0]));
        Assert.Equal(cells, Cells(Render(map, "--layers", changes)));
        var sheet = Render(map, "--view", $"a={changes}");
        // A view's picture starts below its title.
        Assert.Equal(cells, string.Concat(Enumerable.Range(0, 6).Select(i => At(sheet, 1, 24 + i % 3 * 2, 24 + 30 + i / 3 * 2 + 1))));
    }

    [Fact]
    public void AnEqualsLayerIsntDrawn()
    {
        var map = Map(("Room", [5, 0, 0, 0, 0, 0]));
        Assert.Equal(255, Render(map, "--hidden").Data[3]);
        Assert.Equal(0, Render(map, "--hidden", "--layers", "=Room").Data[3]);
    }

    [Fact]
    public void TheArtStaysVisibleInsideAndTheKeyGoesBelow()
    {
        var level = Level("Level6Map");
        Cli.Run("render", level, png, "--box", "0,0,20,30");
        var art = ReadPng(png);
        var image = Render(level, "--box", "0,0,20,30");
        Assert.True(image.Height > art.Height);
        var solid = Gids(level, "GameplayLayer");
        var width = solid.Length / (int.Parse(Cli.Run("info", level).Split(' ')[1].Split('x')[1]));
        // A cell of StandardTileset 0 with others all around it, away from the outline.
        var (x, y) = Enumerable.Range(0, 28 * 18).Select(i => (X: 1 + i % 18, Y: 1 + i / 18))
            .First(c => new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) }.All(d => solid[(c.Y + d.Item2) * width + c.X + d.Item1] == 1));
        int Pixel(ImageResult picture, int channel) => picture.Data[((y * 16 + 8) * picture.Width + x * 16 + 8) * 4 + channel];
        Assert.Equal(Math.Floor(Pixel(art, 0) * 0.55 + 255 * 0.45 + 0.5), Pixel(image, 0));
        Assert.Equal(Math.Floor(Pixel(art, 1) * 0.55 + 0.5), Pixel(image, 1));
    }

    [Fact]
    public void GlueMarkersGoOnTopOfTheCollision()
    {
        var level = Level("Level6Map");
        var screen = Write("""{"NamedObjects":[{"InstanceName":"A","SourceClassType":"B","InstructionSaves":[{"Member":"X","Value":40},{"Member":"Y","Value":-40}]}]}""", ".glsj");
        var plain = Render(level, "--box", "0,0,5,5");
        var image = Render(level, "--box", "0,0,5,5", "--glue", screen);
        Assert.Equal([255, 255, 255, 255], image.Data.AsSpan((32 * image.Width + 34) * 4, 4).ToArray());
        // Away from the marker nothing changes.
        Assert.Equal(plain.Data.AsSpan((70 * plain.Width + 70) * 4, 4).ToArray(), image.Data.AsSpan((70 * image.Width + 70) * 4, 4).ToArray());
    }

    [Fact]
    public void ALayersShapesComeFromTheTilesetOfItsFirstTile() => Assert.Equal("......", Cells(Render(Map(("L", [5, 1, 0, 0, 0, 0])))));

    [Fact]
    public void RefusesOtherShapesOnlyWhenCollisionIsAsked()
    {
        var tileset = Path.GetFileNameWithoutExtension(Write("""
            <tileset name="x" tilewidth="2" tileheight="2" tilecount="4" columns="2"><image source="art.png" width="4" height="4"/>
            <tile id="0" type="SolidCollision"><objectgroup><object id="0" x="0" y="0" width="2" height="2"><ellipse/></object></objectgroup></tile></tileset>
            """, ".tsx"));
        var map = Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0]), tilesets: tileset));
        Assert.Contains("not a plain rectangle or polygon", Assert.Throws<CliError>(() => Render(map)).Message);
        Cli.Run("render", map, png);
    }
}

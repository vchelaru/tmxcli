using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class AreaDiffTests
{
    [Fact]
    public void ComparesTheAreaBothMapsHave()
    {
        var map = SmallMap("L", 1, 2, 3, 4, 1, 2);
        var (wider, changed) = (NewSmallPath(), NewSmallPath());
        Cli.Run("resize", map, wider, "--size", "5,2");
        const string note = "the maps differ in size, 5x2 and 3x2; compared only the area both have, 0,0,3,2\n";
        Assert.Equal(note + "all cells are the same", Cli.Run("diff", wider, map));
        Cli.Run("set", wider, changed, "--layer", "L", "--box", "2,1,2,1", "--tile", "one:0");
        Assert.Equal(note + "L 1 cells differ, bounds 2,1,1,1\n one:0 -> one:1 x1\n  1: 2", Cli.Run("diff", changed, map));
        Assert.StartsWith(note, Cli.Run("diff", changed, map, "--collision"));
    }

    // 0 is a full square, 1 a slope, 2 the lower half and 3 the upper half; the gids are one higher. Tileset two starts at 5: no collision.
    static readonly string Shapes = Path.GetFileNameWithoutExtension(Write("""
        <tileset name="x" tilewidth="2" tileheight="2" tilecount="4" columns="2"><image source="art.png" width="4" height="4"/>
        <tile id="0" type="SolidCollision"><objectgroup><object id="0" x="0" y="0" width="2" height="2"/></objectgroup></tile>
        <tile id="1" type="SolidCollision"><objectgroup><object id="0" x="0" y="0"><polygon points="0,0 2,1 2,2 0,2"/></object></objectgroup></tile>
        <tile id="2" type="SolidCollision"><objectgroup><object id="0" x="0" y="1" width="2" height="1"/></objectgroup></tile>
        <tile id="3" type="SolidCollision"><objectgroup><object id="0" x="0" y="0" width="2" height="1"/></objectgroup></tile></tileset>
        """, ".tsx"));

    static string Map(params (string Name, uint[] Gids)[] layers) =>
        Write(MapXml(string.Concat(layers.Select((l, i) => LayerXml(l.Name, l.Gids, id: i + 1))), tilesets: $"{Shapes} two"));

    static string Diff(string map, params string[] options) => Cli.Run(["diff", map, map, .. options]);
    static string Refusal(string map, params string[] options) => Assert.Throws<CliError>(() => Diff(map, options)).Message;

    [Fact]
    public void ComparesTwoAreasAndListsTheSecondOnesCells()
    {
        var map = SmallMap("L", 1, 2, 3, 2, 3, 3);
        Assert.Equal("L 2 cells differ, bounds 1,1,2,1\n one:0 -> one:2 x1\n  1: 1\n one:1 -> one:2 x1\n  1: 2", Diff(map, "--box", "0,0,2,1", "--to", "1,1"));
        Assert.Equal("all cells are the same", Diff(map, "--box", "1,0,2,1", "--to", "0,1"));
        // Only the box is compared between two maps.
        Assert.Equal("all cells are the same", Cli.Run("diff", map, SmallMap("L", 9, 2, 3, 9, 9, 9), "--box", "1,0,2,1"));
    }

    [Theory]
    [InlineData("h", "2,0,10,12", "20,5"), InlineData("v", "2,0,10,12", "20,5"), InlineData(null, "2,0,10,12", "20,5")]
    public void FindsNothingAfterACopyWithTheSameOptionsAndTheOneCellChangedLater(string? direction, string box, string to)
    {
        var level = Level("FieldMap");
        var output = NewPath(level);
        string[] options = ["--box", box, "--to", to, .. direction == null ? Array.Empty<string>() : ["--mirror", direction]];
        // From the original, since the areas could overlap.
        Cli.Run(["copy", level, output, "--from", level, "--all-layers", .. options]);
        Assert.Equal("all cells are the same", Cli.Run(["diff", level, output, .. options]));
        Assert.StartsWith("the collision is the same\n", Cli.Run(["diff", level, output, "--collision", .. options]));
        Cli.Run("set", output, output, "--layer", "GameplayLayer", "--at", "22,7", "--tile", "StandardTileset:12", "--flip", "D");
        Assert.StartsWith("GameplayLayer 1 cells differ, bounds 22,7,1,1\n", Cli.Run(["diff", level, output, .. options]));
        Assert.StartsWith("collision 1 cells differ, bounds 22,7,1,1\n", Cli.Run(["diff", level, output, "--collision", .. options]));
    }

    [Fact]
    public void MirroredTilesThatLookOrCollideTheSameAreNotListed()
    {
        // Gid 1 is a full square: mirrored it collides the same. Gid 2, the slope, doesn't. Gid 5 has no collision and looks different mirrored.
        var output = Diff(Map(("L", [1, 2, 5, 5, 2, 1])), "--box", "0,0,3,1", "--to", "0,1", "--mirror", "h");
        Assert.Equal($"L 2 cells differ, bounds 0,1,2,1\n two:0/H -> two:0 x1\n  1: 0\n {Shapes}:1/H -> {Shapes}:1 x1\n  1: 1", output);
        // A tile of one color looks the same mirrored.
        var plain = Path.GetFileNameWithoutExtension(Write("""<tileset name="x" tilewidth="2" tileheight="2" tilecount="4" columns="2"><image source="plain.png" width="4" height="4"/></tileset>""", ".tsx"));
        Canvas.WritePng(Path.Combine(Path.GetDirectoryName(SmallTileset)!, "plain.png"), [.. Enumerable.Repeat((byte)255, 64)], 4, 4);
        var map = Write(MapXml(LayerXml("L", [1, 0, 0, 1, 0, 0]), tilesets: plain));
        Assert.Equal("all cells are the same", Diff(map, "--box", "0,0,1,1", "--to", "0,1", "--mirror", "h"));
    }

    [Fact]
    public void ComparesCollisionAcrossLayersByTheAreaItCovers()
    {
        // Full squares above; below, one made of two halves on two layers, then a half, then a slope.
        var map = Map(("A", [1, 1, 1, 3, 0, 0]), ("B", [0, 0, 0, 4, 4, 2]));
        Assert.StartsWith("collision 2 cells differ, bounds 1,1,2,1\n SolidCollision 100% -> SolidCollision 50% x1\n  1: 1\n SolidCollision 100% -> SolidCollision 75% x1\n  1: 2\n",
            Diff(map, "--collision", "--box", "0,0,3,1", "--to", "0,1"));
        // =B clears what A has below, and -A leaves only B.
        Assert.Contains("SolidCollision 100% -> SolidCollision 50% x2", Diff(map, "--collision", "--box", "0,0,2,1", "--to", "0,1", "--layers", "=B"));
        Assert.Contains("none -> SolidCollision 50% x2", Diff(map, "--collision", "--box", "0,0,2,1", "--to", "0,1", "--layers", "-A"));
    }

    [Theory]
    [InlineData("h", H, V), InlineData("v", V, H)]
    public void MirrorsSlopes(string direction, uint right, uint wrong)
    {
        string Compare(uint flip) => Diff(Map(("L", [2, 0, 0, 2 | flip, 0, 0])), "--collision", "--box", "0,0,1,1", "--to", "0,1", "--mirror", direction);
        Assert.StartsWith("the collision is the same\n", Compare(right));
        Assert.Contains("(another shape)", Compare(wrong));
    }

    [Fact]
    public void SaysWhenOnlyTheShapeDiffers() =>
        Assert.StartsWith("collision 1 cells differ, bounds 1,0,1,1\n SolidCollision 50% -> SolidCollision 50% (another shape) x1\n  0: 1\n",
            Diff(Map(("L", [3, 4, 0, 0, 0, 0])), "--collision", "--box", "0,0,1,1", "--to", "1,0"));

    [Theory]
    [InlineData("outside the 3x2 map", "--box", "0,0,2,2", "--to", "2,0"), InlineData("need --box", "--mirror", "h"), InlineData("needs --collision", "--layers", "-L")]
    public void Refuses(string message, params string[] options) => Assert.Contains(message, Refusal(SmallMap("L", 1, 1, 1, 1, 1, 1), options));
}

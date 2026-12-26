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
    string output = "";

    // The layers are hidden, so only collision shows.
    static string Map(params (string Name, uint[] Gids)[] layers) =>
        Write(MapXml(string.Concat(layers.Select((l, i) => LayerXml(l.Name, l.Gids, " visible=\"0\"", i + 1))), tilesets: $"{Shapes} two"));

    ImageResult Render(string map, params string[] options)
    {
        output = Cli.Run(["render", map, png, "--collision", .. options]);
        return ReadPng(png);
    }

    /// <summary>"#" for red, "p" for white and "." for nothing or just art, which is nearly black, at a place in map pixels.</summary>
    static char At(ImageResult image, int scale, double x, double y)
    {
        var p = image.Data.AsSpan(((int)(y * scale) * image.Width + (int)(x * scale)) * 4, 4);
        return p[0] < 90 ? '.' : p[1] < 50 ? '#' : 'p';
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
    public void ATypeWithoutShapesFillsItsCellsAndATileMissingItsTypesShapeDependsOnTheEngine()
    {
        var map = Map(("L", [1, 3, 4, 0, 1, 0]));
        Assert.Equal("#.p.#.", Cells(Render(map, "--engine", "frb1", "--type", "PitCollision")));
        Assert.EndsWith("\ncollision rule: frb1 (--engine)\ncollision: SolidCollision #ff0000, PitCollision #ffffff", output);
        Assert.Equal("##p.#.", Cells(Render(map, "--engine", "frb2", "--type", "PitCollision")));
        // Unknown: a tile that may be solid is shown.
        Assert.Equal("##p.#.", Cells(Render(map, "--type", "PitCollision")));
        Assert.Contains("\ncollision rule: frb2 (the default: ", output);
        // Its name alone doesn't tell that it collides.
        Assert.Equal("##..#.", Cells(Render(map)));
        Assert.Contains("other tile types, not drawn or compared: PitCollision (1 cells)", output);
    }

    /// <summary>A map in a Content folder below a project with this reference, and its tileset.</summary>
    static string MapInProject(string? reference, string gitAt = ".")
    {
        var root = Directory.CreateDirectory(Path.Combine(FolderWithoutTilesets, Path.GetRandomFileName())).FullName;
        var content = Directory.CreateDirectory(Path.Combine(root, "Game", "Content")).FullName;
        if (reference != null) File.WriteAllText(Path.Combine(root, "Game.csproj"), $"<Project><ItemGroup>{reference}</ItemGroup></Project>");
        // The closest project doesn't say which engine it is.
        File.WriteAllText(Path.Combine(root, "Game", "Other.csproj"), "<Project/>");
        if (gitAt != "") Directory.CreateDirectory(Path.Combine(root, gitAt, ".git"));
        foreach (var file in new[] { Shapes + ".tsx", "two.tsx", "art.png" }) File.Copy(Path.Combine(Path.GetDirectoryName(SmallTileset)!, file), Path.Combine(content, file));
        var map = Path.Combine(content, "Map.tmx");
        File.Copy(Map(("L", [1, 3, 4, 0, 1, 0])), map);
        return map;
    }

    [Fact]
    public void NamesOtherTypesAndAddsThoseAskedFor()
    {
        // In tileset one, 0 and 1 are Solid and 2 is Door.
        var map = Write(MapXml(LayerXml("L", [1, 3, 2, 0, 3, 0], " visible=\"0\"")));
        Render(map);
        Assert.EndsWith("\nother tile types, not drawn or compared: Door (2 cells), Solid (2 cells); --type <name> adds one the game collides with\nno collision", output);
        Assert.Equal(".#..#.", Cells(Render(map, "--type", "Door")));
        Assert.EndsWith("compared: Solid (2 cells); --type <name> adds one the game collides with\ncollision: Door #ff0000", output);
        // An added type doesn't take another's color.
        Render(Map(("L", [3, 4, 0, 0, 0, 0])), "--type", "PitCollision");
        Assert.Contains("SolidCollision #ff0000, PitCollision #ffffff", output);
        Render(map, "--type", "Door", "--type", "Solid");
        Assert.DoesNotContain("other tile types", output);

        var other = Write(MapXml(LayerXml("L", [1, 0, 2, 0, 3, 0], " visible=\"0\"")));
        Assert.StartsWith("the collision is the same\n", Cli.Run("diff", map, other, "--collision"));
        Assert.Contains("\n Door 100% -> none x1\n  0: 1\n", Cli.Run("diff", map, other, "--collision", "--type", "Door"));
        Assert.Contains("no tile has type Lader. Types: Door, Solid", Assert.Throws<CliError>(() => Render(map, "--type", "Lader")).Message);
        Assert.Contains("needs --collision", Assert.Throws<CliError>(() => Cli.Run("render", map, png, "--type", "Door")).Message);
        Assert.Contains("needs --collision", Assert.Throws<CliError>(() => Cli.Run("diff", map, map, "--type", "Door")).Message);
    }

    [Fact]
    public void WithoutARepositoryAProjectCountsWhenTheMapIsInItsContentFolder()
    {
        const string frb1 = "<PackageReference Include=\"FlatRedBallDesktopGL\" />";
        var map = MapInProject(frb1, "");
        // Game.csproj is above Game/Content, so the map isn't in its own Content folder.
        Render(map);
        Assert.Contains("collision rule: frb2 (the default: ", output);
        var game = Directory.GetParent(map)!.Parent!.FullName;
        File.WriteAllText(Path.Combine(game, "Other.csproj"), $"<Project>{frb1}</Project>");
        Render(map);
        Assert.Contains("collision rule: frb1 (Other.csproj)", output);
    }

    [Theory]
    [InlineData("<PackageReference Include=\"FlatRedBall2.MonoGame\" />", ".", "##p.#.", "frb2 (Game.csproj)")]
    [InlineData("<ProjectReference Include=\"..\\src\\FlatRedBall2.csproj\" />", ".", "##p.#.", "frb2 (Game.csproj)")]
    [InlineData("<ProjectReference Include=\"..\\FlatRedBall\\FlatRedBallDesktopGL.csproj\" />", ".", "#.p.#.", "frb1 (Game.csproj)")]
    [InlineData("<PackageReference Include=\"MonoGame.Framework.DesktopGL\" />", ".", "##p.#.", "frb2 (the default: ")]
    // Without a repository, or above it, the project may be unrelated.
    [InlineData("<PackageReference Include=\"FlatRedBallDesktopGL\" />", "", "##p.#.", "frb2 (the default: ")]
    [InlineData("<PackageReference Include=\"FlatRedBallDesktopGL\" />", "Game", "##p.#.", "frb2 (the default: ")]
    [InlineData("<PackageReference Include=\"FlatRedBallDesktopGL\" />", ".", "#.p.#.", "frb1 (Game.csproj)")]
    public void TheEngineComesFromTheMapsProject(string reference, string gitAt, string cells, string rule)
    {
        Assert.Equal(cells, Cells(Render(MapInProject(reference, gitAt), "--type", "PitCollision")));
        Assert.Contains($"\ncollision rule: {rule}", output);
    }

    [Fact]
    public void DiffUsesTheSameRuleForAMapOutsideAProject()
    {
        const string frb1 = "<PackageReference Include=\"FlatRedBallDesktopGL\" />", frb2 = "<PackageReference Include=\"FlatRedBall2.MonoGame\" />";
        var (one, two, loose) = (MapInProject(frb1), MapInProject(frb2), MapInProject(null));
        Assert.Equal("the collision is the same\ncollision rule: frb1 (Game.csproj)", Cli.Run("diff", loose, one, "--collision", "--type", "PitCollision"));
        Assert.Equal("the collision is the same\ncollision rule: frb1 (Game.csproj)", Cli.Run("diff", one, loose, "--collision", "--type", "PitCollision"));
        Assert.Equal($"collision 1 cells differ, bounds 1,0,1,1\n none -> SolidCollision 100% x1\n  0: 1\n{one}: collision rule: frb1 (Game.csproj)\n{two}: collision rule: frb2 (Game.csproj)",
            Cli.Run("diff", one, two, "--collision", "--type", "PitCollision"));
        Assert.StartsWith("the collision is the same\n", Cli.Run("diff", one, two, "--collision", "--engine", "frb2"));
        // Tile 2 mirrored: a full cell collides the same, while a tile without collision is compared by its art.
        var mirrored = Map(("L", [3, 3 | H, 0, 0, 0, 0]));
        string Mirror(string engine) => Cli.Run("diff", mirrored, mirrored, "--box", "0,0,1,1", "--to", "1,0", "--mirror", "h", "--engine", engine);
        Assert.Equal("all cells are the same", Mirror("frb2"));
        var plain = Map(("L", [3, 3, 0, 0, 0, 0]));
        string Plain(string engine) => Cli.Run("diff", plain, plain, "--box", "0,0,1,1", "--to", "1,0", "--mirror", "h", "--engine", engine);
        Assert.Equal("all cells are the same", Plain("frb2"));
        Assert.Contains("1 cells differ", Plain("frb1"));
    }

    [Fact]
    public void InFrb2EveryTilesetOfALayerCountsAndOtherShapesAreIgnored()
    {
        Assert.Equal(".#....", Cells(Render(Map(("L", [5, 1, 0, 0, 0, 0])), "--engine", "frb2")));
        // 0 has only an ellipse, so it fills its cell. 1 has an ellipse and its lower half. 2 names another type on its shape.
        var tileset = Path.GetFileNameWithoutExtension(Write("""
            <tileset name="x" tilewidth="2" tileheight="2" tilecount="4" columns="2"><image source="art.png" width="4" height="4"/>
            <tile id="0" type="SolidCollision"><objectgroup><object id="0" x="0" y="0" width="2" height="2"><ellipse/></object></objectgroup></tile>
            <tile id="1" type="SolidCollision"><objectgroup><object id="0" x="0" y="0" width="2" height="2"><ellipse/></object><object id="1" x="0" y="1" width="2" height="1"/></objectgroup></tile>
            <tile id="2" type="SolidCollision"><objectgroup><object id="0" type="PitCollision" x="0" y="0" width="2" height="2"/></objectgroup></tile></tileset>
            """, ".tsx"));
        var image = Render(Write(MapXml(LayerXml("L", [1, 2, 3, 0, 0, 0], " visible=\"0\""), tilesets: tileset)), "--engine", "frb2");
        Assert.Equal("#.#", string.Concat(new[] { 0.5, 2.5, 4.5 }.Select(x => At(image, 1, x, 0.5))));
        Assert.Equal("###", string.Concat(new[] { 0.5, 2.5, 4.5 }.Select(x => At(image, 1, x, 1.5))));
        Assert.EndsWith("\ncollision: SolidCollision #ff0000", output);
    }

    [Fact]
    public void SaysWhenFrb2CollisionObjectsAreMissing()
    {
        var map = Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0]) +
            " <objectgroup id=\"2\" name=\"O\">\r\n  <object id=\"1\" type=\"SolidCollision\" x=\"0\" y=\"0\" width=\"4\" height=\"2\"/>\r\n  <object id=\"2\" type=\"Door\" x=\"0\" y=\"0\" width=\"4\" height=\"2\"/>\r\n </objectgroup>\r\n", tilesets: $"{Shapes} two"));
        const string warning = "\nnot included: 1 collision objects on object layers in ";
        Render(map, "--engine", "frb2");
        Assert.Contains(warning, output);
        Assert.Contains(warning, Cli.Run("diff", map, map, "--collision", "--engine", "frb2"));
        Render(map, "--engine", "frb1");
        Assert.DoesNotContain("not included", output);
    }

    [Fact]
    public void RefusesAnEngineItDoesntKnowOrThatDoesNothing()
    {
        var map = Map(("L", [1, 0, 0, 0, 0, 0]));
        Assert.Contains("--engine takes frb1 or frb2: frb3", Assert.Throws<CliError>(() => Render(map, "--engine", "frb3")).Message);
        Assert.Contains("needs --collision", Assert.Throws<CliError>(() => Cli.Run("render", map, png, "--engine", "frb1")).Message);
        Assert.Contains("needs --collision or --mirror", Assert.Throws<CliError>(() => Cli.Run("diff", map, map, "--engine", "frb1")).Message);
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
        var level = Level("FieldMap");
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
        var level = Level("FieldMap");
        var screen = Write("""{"NamedObjects":[{"InstanceName":"A","SourceClassType":"B","InstructionSaves":[{"Member":"X","Value":40},{"Member":"Y","Value":-40}]}]}""", ".glsj");
        var plain = Render(level, "--box", "0,0,5,5");
        var image = Render(level, "--box", "0,0,5,5", "--glue", screen);
        Assert.Equal([255, 255, 255, 255], image.Data.AsSpan((32 * image.Width + 34) * 4, 4).ToArray());
        // Away from the marker nothing changes.
        Assert.Equal(plain.Data.AsSpan((70 * plain.Width + 70) * 4, 4).ToArray(), image.Data.AsSpan((70 * image.Width + 70) * 4, 4).ToArray());
    }

    [Fact]
    public void InFrb1ALayersShapesComeFromTheTilesetOfItsFirstTile() => Assert.Equal("......", Cells(Render(Map(("L", [5, 1, 0, 0, 0, 0])), "--engine", "frb1")));

    [Fact]
    public void RefusesOtherShapesOnlyWhenCollisionIsAsked()
    {
        var tileset = Path.GetFileNameWithoutExtension(Write("""
            <tileset name="x" tilewidth="2" tileheight="2" tilecount="4" columns="2"><image source="art.png" width="4" height="4"/>
            <tile id="0" type="SolidCollision"><objectgroup><object id="0" x="0" y="0" width="2" height="2"><ellipse/></object></objectgroup></tile></tileset>
            """, ".tsx"));
        var map = Write(MapXml(LayerXml("L", [1, 0, 0, 0, 0, 0]), tilesets: tileset));
        Assert.Contains("not a plain rectangle or polygon", Assert.Throws<CliError>(() => Render(map, "--engine", "frb1")).Message);
        Cli.Run("render", map, png);
    }

    [Fact]
    public void OutlineLeavesTheArtInsideVisible()
    {
        var map = Map(("L", [1, 1, 1, 1, 1, 1]));
        var filled = Render(map, "--scale", "8");
        var outlined = Render(Map(("L", [1, 0, 0, 0, 0, 0])), "--scale", "8", "--outline");
        Assert.Equal('#', At(filled, 8, 0.9, 0.9));
        Assert.Equal('.', At(outlined, 8, 0.9, 0.9));
        Assert.Equal('#', At(outlined, 8, 1.95, 1));
        Assert.Equal('.', At(outlined, 8, 2.05, 1));
        Assert.Contains("--outline says how collision is drawn", Assert.Throws<CliError>(() => Cli.Run("render", map, png, "--outline")).Message);
    }
}

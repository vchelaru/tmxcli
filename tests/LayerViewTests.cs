using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class LayerViewTests
{
    readonly string png = NewSmallPath(".png");
    // Every layer covers the first cell with its own gray: tile 0 starts with 0, tile 1 with 2, tile 2 with 8, tile 3 with 10.
    readonly string map = Write(MapXml(LayerXml("Base", [1, 0, 0, 0, 0, 0]) + LayerXml("Boots_A", [2, 0, 0, 0, 0, 0], id: 2) + LayerXml("Boots_B", [3, 0, 0, 0, 0, 0], id: 3) +
        LayerXml("Old One", [4, 0, 0, 0, 0, 0], " visible=\"0\"", 4)));

    int Top(params string[] options)
    {
        Cli.Run(["render", map, png, .. options]);
        return ReadPng(png).Data[0];
    }

    string Refusal(params string[] options) => Assert.Throws<CliError>(() => Top(options)).Message;

    [Theory]
    [InlineData("", 8), InlineData("-Boots_B", 2), InlineData("-Boots_*", 0), InlineData("-Boots_* +Boots_A", 2), InlineData("+Boots_A -Boots_*", 0), InlineData("+'Old One'", 10), InlineData("-* +*_A", 2), InlineData("-*oo*s_*", 0), InlineData("-*ts_*B", 2)]
    public void LayersShowsAndHidesInOrder(string changes, int top) => Assert.Equal(top, Top("--layers", changes));

    [Fact]
    public void LayersStartsFromAllLayersWithHidden() => Assert.Equal(10, Top("--hidden", "--layers", "-Boots_*"));

    [Fact]
    public void ViewsStartFromLayersAndGetTitles()
    {
        var output = Cli.Run("render", map, png, "--scale", "4", "--layers", "-Boots_B", "--view", "First", "--view", "Two (b)=-Boots_A", "--view", "3 x=5=+Old*");
        var image = ReadPng(png);
        // 24x16 pictures under titles of 60 pixels; the widest title is 7 characters of 6 dots of 6 pixels, less the last gap.
        const int cell = 246, row = 60 + 16;
        Assert.Equal($"{24 + cell + 24}x{24 + 3 * (row + 24)}, 1 views per row:\n  First\n  Two (b)\n  3 x=5", output);
        foreach (var (i, title, gray) in new[] { (0, "First", 2), (1, "Two (b)", 0), (2, "3 x=5", 10) })
        {
            var top = 24 + i * (row + 24);
            Assert.Equal(gray, image.Data[((top + 60) * image.Width + 24) * 4]);
            Assert.True(Enumerable.Range(0, PixelFont.Height).All(y => Enumerable.Range(0, PixelFont.Width(title)).All(x =>
                (image.Data[((top + y * 6) * image.Width + 24 + x * 6) * 4] == 255) == PixelFont.IsInk(title, x, y))), title);
        }
    }

    [Fact]
    public void AViewDoesntShowWhatTheOneBeforeItDrew()
    {
        Cli.Run("render", map, png, "--box", "0,0,1,1", "--view", "a", "--view", "b=-*");
        var image = ReadPng(png);
        // 2x2 pictures side by side under titles of 30 pixels, each as wide as its title of 15. The sheet's background is 40.
        Assert.Equal((102, 80), (image.Width, image.Height));
        int Gray(int left) => image.Data[((24 + 30) * image.Width + left) * 4];
        Assert.Equal((8, 40), (Gray(24), Gray(24 + 15 + 24)));
    }

    [Fact]
    public void EveryViewGetsTheGlueMarkers()
    {
        var level = Level("FieldMap");
        var screen = Write("""{"NamedObjects":[{"InstanceName":"A","SourceClassType":"B","InstructionSaves":[{"Member":"X","Value":40},{"Member":"Y","Value":-40}]}]}""", ".glsj");
        Assert.EndsWith("items (number name type cell)\n  1 A B 2,2", Cli.Run("render", level, png, "--box", "0,0,5,5", "--glue", screen, "--view", "a", "--view", "b=-Ground"));
        var image = ReadPng(png);
        // Two 80x80 pictures under titles of 30 pixels; a marker's corner is 6 left of and 8 above its item.
        var corners = Enumerable.Range(0, image.Width).Where(x => image.Data.AsSpan(((24 + 30 + 32) * image.Width + x) * 4, 4).SequenceEqual(new byte[] { 255, 255, 255, 255 }));
        Assert.Equal([.. Enumerable.Range(24 + 34, 12), .. Enumerable.Range(24 + 80 + 24 + 34, 12)], corners);
    }

    [Theory]
    [InlineData("no layer matches Boot_*. Layers: Base", "--layers", "-Boot_*"), InlineData("no layer matches Boots_A*A", "--layers", "-Boots_A*A"), InlineData("no layer matches Boots*x*_B", "--layers", "-Boots*x*_B"), InlineData("no layer matches X", "--view", "a=+X"), InlineData("expected +<layer>, -<layer> or =<layer> for each. A title that has", "--view", "x=5, hill"), InlineData("no layer matches X", "--view", "x=5, y==X"), InlineData("expected +<layer>, -<layer> or =<layer>, got Base", "--layers", "Base")]
    [InlineData("needs a title", "--view", "=-Base"), InlineData("can't be combined", "--layer", "Base", "--view", "a"), InlineData("doesn't apply to --ids", "--ids", "--view", "a")]
    public void Refuses(string message, params string[] options) => Assert.Contains(message, Refusal(options));
}

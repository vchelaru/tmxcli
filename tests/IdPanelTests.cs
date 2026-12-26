using System.Text.RegularExpressions;
using StbImageSharp;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class IdPanelTests
{
    readonly string png = NewSmallPath(".png");
    // Tileset two starts at 5. Hidden is hidden and nearly transparent, as GameplayLayer is in the game's maps.
    readonly string map = Write(MapXml(LayerXml("Mixed", [2, 7 | H | D, 0, 0, 0, 0]) + LayerXml("Empty", new uint[6], id: 2) + LayerXml("Hidden", [0, 0, 0, 3, 0, 0], " visible=\"0\" opacity=\"0.1\"", 3)));

    // Where a panel's cells start: the margin, then the y labels and the title.
    const int CellsLeft = 24 + 40, CellsTop = 24 + 54, Cell = 64;

    /// <summary>Whether the text is drawn at this place, white on its plate.</summary>
    static bool Shows(ImageResult image, string text, int left, int top) =>
        Enumerable.Range(0, PixelFont.Height).All(y => Enumerable.Range(0, PixelFont.Width(text)).All(x =>
            (image.Data[((top + y * 2) * image.Width + left + x * 2) * 4 + 1] == 255) == PixelFont.IsInk(text, x, y)));

    [Fact]
    public void ListsPanelsWithTheirTilesetsAndTheEmptyLayers()
    {
        var output = Cli.Run("render", map, png, "--ids", "--box", "0,0,3,2");
        Assert.EndsWith(" panels per row:\n  Mixed (A=one B=two)\n  Hidden (one, hidden)\nempty in the box: Empty", output);
        Assert.DoesNotContain("Hidden", Cli.Run("render", map, png, "--ids", "--box", "0,0,3,2", "--layer", "Mixed"));
    }

    [Fact]
    public void DrawsIdsFlipsTilesetLettersAndCells()
    {
        Cli.Run("render", map, png, "--ids", "--box", "1,0,2,2", "--layer", "Mixed");
        var image = ReadPng(png);
        Assert.True(Shows(image, "Mixed", 24, 24));
        // Only two is in this box, so no letter.
        Assert.True(Shows(image, "two", 24, 24 + 18));
        Assert.True(Shows(image, "1", CellsLeft + 27, CellsTop - 18));
        Assert.True(Shows(image, "2", CellsLeft + Cell + 27, CellsTop - 18));
        Assert.True(Shows(image, "1", CellsLeft - 14, CellsTop + Cell + 25));
        Assert.True(Shows(image, "2", CellsLeft + 2, CellsTop + 2));
        Assert.True(Shows(image, "HD", CellsLeft + 2, CellsTop + Cell - 17));

        Cli.Run("render", map, png, "--ids", "--box", "0,0,2,1", "--layer", "Mixed");
        image = ReadPng(png);
        Assert.True(Shows(image, "1", CellsLeft + 2, CellsTop + 2));
        Assert.True(Shows(image, "A", CellsLeft + Cell - 13, CellsTop + Cell - 17));
        Assert.True(Shows(image, "B", CellsLeft + Cell * 2 - 13, CellsTop + Cell - 17));
    }

    [Fact]
    public void DrawsTheArtAtFullOpacity()
    {
        Cli.Run("render", map, png, "--ids", "--box", "0,1,1,1", "--layer", "Hidden");
        var image = ReadPng(png);
        // Tile 2 of the art is 8 9 / 12 13; this is the middle of its top-right pixel.
        Assert.Equal(9, image.Data[((CellsTop + 24) * image.Width + CellsLeft + 56) * 4]);
    }

    [Fact]
    public void RefusesABoxTooBigToReadAndNamesOneThatFits()
    {
        var level = Level("FieldMap");
        var message = Assert.Throws<CliError>(() => Cli.Run("render", level, png, "--ids")).Message;
        Assert.Contains("over the limit of 2000x2000", message);
        var size = Regex.Match(message, @"a box of (\d+)x\1 fits").Groups[1].Value;
        Cli.Run("render", level, png, "--ids", "--box", $"20,20,{size},{size}");
        Assert.InRange(Math.Max(ReadPng(png).Width, ReadPng(png).Height), 1, 2000);
    }

    [Fact]
    public void RefusesABoxWithoutTilesAndOptionsThatDontApply()
    {
        Assert.Contains("no tiles in box 2,1,1,1 on Mixed, Empty, Hidden", Assert.Throws<CliError>(() => Cli.Run("render", map, png, "--ids", "--box", "2,1,1,1")).Message);
        Assert.Contains("--scale doesn't apply to --ids", Assert.Throws<CliError>(() => Cli.Run("render", map, png, "--ids", "--scale", "2")).Message);
    }

    [Fact]
    public void LettersReachBelowTheBaselineOnlyWhereTheyShould()
    {
        bool IsLow(char c) => Enumerable.Range(0, 5).Any(x => PixelFont.IsInk($"{c}", x, PixelFont.Height));
        Assert.Equal("gjpqy", string.Concat(Enumerable.Range(' ', 95).Select(c => (char)c).Where(IsLow)));
    }
}

using System.Diagnostics;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class BatchTests
{
    readonly string map = SmallMap("L", 1, 2, 3, 0, 0, 0);
    readonly string output = NewSmallPath();

    static string Lines(params string[] lines) => Write(string.Join("\r\n", lines), ".txt");

    string Refusal(params string[] lines) => Assert.Throws<CliError>(() => Cli.Run("batch", map, output, "--file", Lines(lines))).Message;

    [Fact]
    public void WritesTheSameBytesAsTheCommandsOneByOne()
    {
        var level = Level("FieldMap");
        var (one, batch) = (NewPath(level), NewPath(level));
        string[][] commands =
        [
            ["copy", "--all-layers", "--box", "30,20,8,6", "--to", "2,3", "--mirror", "h"],
            ["set", "--layer", "GameplayLayer", "--box", "3,4,2,1", "--tile", "StandardTileset:42", "--flip", "HD"],
            ["layer", "--add", "New One", "--below", "GameplayLayer"],
            ["copy", "--from", one, "--layer", "Ground", "--to-layer", "New One", "--box", "0,0,9,9", "--to", "5,5"],
            ["layer", "--add", "Things", "--objects"],
            ["object", "--add", "polygon", "--group", "Things", "--at", "8,8", "--points", "0,0 0,80 48,80", "--name", ""],
            ["layer", "--set", "New One", "--tint", "#ff8000"],
            ["resize", "--size", "60,50", "--crop"],
        ];
        File.Copy(level, one);
        foreach (var c in commands) Cli.Run([c[0], one, one, .. c[1..]]);

        File.Copy(level, batch);
        // --from the map itself has to read the edits the batch hasn't saved yet.
        Cli.Run("batch", batch, batch, "--file", Lines([.. commands.Select(c => string.Join(" ", c.Select(a => a == one ? $"'{batch}'" : a == "" || a.Contains(' ') ? $"\"{a}\"" : a)))]));
        Assert.True(Bytes(one) == Bytes(batch));
        Assert.True(Bytes(level) != Bytes(batch));
    }

    [Fact]
    public void SkipsCommentsAndBlankLinesAndReportsEachLine()
    {
        var file = Lines("# move", "", "copy --layer L --box 0,0,1,1 --to 0,1", "  # again", "copy --layer 'L' --box 0,1,1,1 --to 1,1");
        Assert.Equal("line 3: L: 1 cells changed\nline 5: L: 1 cells changed", Cli.Run("batch", map, output, "--file", file));
        Assert.Equal([1, 2, 3, 1, 1, 0], Gids(output, "L"));
    }

    [Theory]
    [InlineData("set --layer X --at 0,0 --clear", "no layer named X")]
    [InlineData("set a.tmx b.tmx --layer L --at 0,0 --clear", "got 2\nUsage: set --layer")]
    [InlineData("render --box 0,0,1,1", "a batch runs only set, replace, paint, block, cut, move, copy, layer, resize, insert, object, map-tileset, not render")]
    [InlineData("layer --add \"A", "a \" is not closed")]
    [InlineData("copy --from missing.tmx --layer L --box 0,0,1,1 --to 0,0", "file not found: missing.tmx")]
    public void WritesNothingAndNamesTheLineThatFails(string line, string message)
    {
        var refusal = Refusal("set --layer L --at 0,0 --clear", "", line);
        Assert.StartsWith($"line 3 failed, so nothing was written: {line}\n", refusal);
        Assert.Contains(message, refusal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void RefusesABatchWithoutCommands() => Assert.Contains("no commands", Refusal("# nothing"));

    [Fact]
    public void ReadsStdinAsUtf8()
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "tmxcli.exe"), ["batch", map, output, "--stdin"]) { RedirectStandardInput = true, RedirectStandardError = true };
        using var process = Process.Start(start)!;
        process.StandardInput.BaseStream.Write("layer --rename L --name Größe\n"u8);
        process.StandardInput.Close();
        Assert.Equal("", process.StandardError.ReadToEnd());
        process.WaitForExit();
        Assert.Contains("Größe", Cli.Run("info", output));
    }
}

using System.Net;
using System.Text.RegularExpressions;
using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>Edits to copies of the maps in Content.</summary>
public class SampleMapTests
{
    public static TheoryData<string> Maps => [.. SampleMaps];

    [Fact]
    public void SampleMapsAreFound() => Assert.Equal(["CaveMap.tmx", "FieldMap.tmx", "TowerMap.tmx"], SampleMaps.Select(Path.GetFileName));

    [Theory, MemberData(nameof(Maps))]
    public void AnEditThatChangesNothingLeavesTheFileByteIdentical(string map)
    {
        var file = SampleMap(map);
        var output = NewPath(file);
        var layers = Regex.Matches(File.ReadAllText(file), "<layer [^>]*? name=\"([^\"]*)\" width=\"(\\d+)\" height=\"(\\d+)\"");
        Assert.NotEmpty(layers);
        foreach (Match l in layers)
        {
            Cli.Run("copy", file, output, "--layer", WebUtility.HtmlDecode(l.Groups[1].Value), "--box", $"0,0,{l.Groups[2]},{l.Groups[3]}", "--to", "0,0");
            Assert.True(Bytes(file) == Bytes(output), $"layer {l.Groups[1]}");
        }
    }

    [Fact]
    public void SetChangesOnlyItsLayersDataTextAndReadsBack()
    {
        var file = Level("FieldMap");
        var output = NewPath(file);
        Cli.Run("set", file, output, "--layer", "GameplayLayer", "--box", "3,4,2,1", "--tile", "StandardTileset:42", "--flip", "HD");

        Assert.StartsWith("StandardTileset:42/HD", Cli.Run("tiles", output, "--layer", "GameplayLayer", "--at", "4,4"));
        var before = Bytes(file).Split("\r\n");
        var after = Bytes(output).Split("\r\n");
        Assert.Equal(before.Length, after.Length);
        var changed = Assert.Single(Enumerable.Range(0, before.Length), i => before[i] != after[i]);
        Assert.Contains("name=\"GameplayLayer\"", before[changed - 2]);
        Assert.StartsWith("GameplayLayer 2 cells differ, bounds 3,4,2,1\n", Cli.Run("diff", file, output));
    }
}

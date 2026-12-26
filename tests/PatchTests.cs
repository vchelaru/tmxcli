using Xunit;

namespace TmxCli.Tests;

/// <summary>block with examples that have an irregular outline.</summary>
public class PatchTests : LetterMaps
{
    // Corners a c g i, sides b d f h, inside e, inner corners s (top left) t (top right) u (bottom left) v (bottom right), on ground k.
    // This has every role a rectangle or a joint needs.
    const string Plus =
        "kkkkkkkkkkkkkkkkk/" +
        "kkabckkkkkkkkkkkk/" +
        "kasetckkkkkkkkkkk/" +
        "kdeeefkkkkkkkkkkk/" +
        "kguevikkkkkkkkkkk/" +
        "kkghikkkkkkkkkkkk/" +
        "kkkkkkkkkkkkkkkkk/" +
        "kkkkkkkkkkkkkkkkk";

    [Fact]
    public void PaintsABoxWithTheCornersOfAPatch()
    {
        Edit("block", Map(("Ground", Plus)), "--like 1,1,5,5 --box 9,1,5,4");
        var rows = Rows(edited, "Ground").Split('/');
        Assert.Equal(["abbbc", "deeef", "deeef", "ghhhi"], rows[1..5].Select(r => r[9..14]));
        Assert.All(rows[1..5], (r, i) => Assert.Equal(Plus.Split('/')[i + 1][..9], r[..9]));
        Assert.Contains("patch in 1,1,5,5: art from Ground", output);
    }

    [Fact]
    public void JoinsWithInnerCorners()
    {
        Edit("block", Map(("Ground", Plus)), "--like 1,1,5,5 --box 9,1,3,3");
        Edit("block", edited, "--like 1,1,5,5 --box 12,1,3,5");
        Assert.Equal(["abbbbc", "deeeef", "ghhuef", "kkkdef", "kkkghi"], Rows(edited, "Ground").Split('/')[1..6].Select(r => r[9..15]));
    }

    [Fact]
    public void RefusesAndNamesAPatchThatHasTheMissingTiles()
    {
        // The first patch has no cell with only a left edge.
        var map = Map(("Ground", "kkkkkkkkkkkkkkkkkk/kkabckkkabckkkkkkk/kasbtckkdefkkkkkkk/kghhhikkdefkkkkkkk/kkkkkkkkghikkkkkkk/kkkkkkkkkkkkkkkkkk"));
        var error = Error("block", map, "--like 1,1,5,3 --box 13,1,4,4");
        Assert.Contains("its edge at the left\n    2: 13\n    3: 13", error);
        Assert.Contains("Add --like 8,1,3,4, which has them", error);
        Edit("block", map, "--like 1,1,5,3 --like 8,1,3,4 --box 13,1,4,4");
        Assert.Equal(["abbc", "deef", "deef", "ghhi"], Rows(edited, "Ground").Split('/')[1..5].Select(r => r[13..17]));
    }

    [Fact]
    public void BringsCollisionAlong()
    {
        var solid = string.Concat(Plus.Select(c => c is 'k' ? '.' : c is '/' ? '/' : 'X'));
        Edit("block", Map(("Ground", Plus), ("Collision", solid)), "--like 1,1,5,5 --box 9,1,3,3");
        Assert.All(Rows(edited, "Collision").Split('/')[1..4], r => Assert.Equal("XXX", r[9..12]));
        Assert.Contains("collision from Collision", output);
    }

    [Fact]
    public void CutAndResizeRefuseAPatch()
    {
        Assert.Contains("rectangles", Error("cut", Map(("Ground", Plus)), "--like 1,1,5,5 --box 2,2,1,1"));
        Assert.Contains("keeps its size and shape", Error("move", Map(("Ground", Plus)), "--box 1,1,5,5 --to 8,1,6,6"));
        Edit("move", Map(("Ground", Plus)), "--box 1,1,5,5 --to 8,1");
        Assert.Equal("kkkkkkkkkabckkkkk", Rows(edited, "Ground").Split('/')[1]);
    }
}

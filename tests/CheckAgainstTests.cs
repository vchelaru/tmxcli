using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class CheckAgainstTests : LetterMaps
{
    // Ground k has collision, but not at 6,3. At the top is an invisible wall.
    readonly string map = Map(("Ground", "~~~~~~~~/~~~~~~~~/~~~~~~~~/~~~~~~~~/~~~~~~~~/~~~~~~~~/~~c~~d~~/kkkkkkkk"), ("Collision", "XXXXXXXX/......../......../......../......../......../......../XXXXXX.X"));

    string Check(string changed) => Cli.Run("check", changed, "--against", map);

    [Fact]
    public void ListsNothingThatWasThere() => Assert.StartsWith($"new since {map}: 0 cells; 9 others were like this before, or continue what was\nhighest step up: none\nwidest gap: 1 cell, from 5,6 to 7,6\n  read as ground: SolidCollision\ncollision rule", Check(map));

    [Fact]
    public void ListsOneWayCollisionInsideTerrain()
    {
        var map = Map(("Art", "............/abbbbc..abbc/deeeef..deef/deeeef..deef/kkkkkkkkkkkk"), ("Coll", "............/JJJJJJ..JJJJ/............/..J........./XXXXXXXXXXXX"));
        Assert.Contains("JumpThroughCollision inside terrain: 1 cells. Elsewhere it is only at the top\n  3: 2\n", Cli.Run("check", map));
        Assert.StartsWith($"new since {map}: 0 cells; 1 others", Cli.Run("check", map, "--against", map));
    }

    [Theory]
    // A pool that is one deep, with a deeper place.
    [InlineData("............/stttttttttts/kkkkttkkkkkk/kkkkkkkkkkkk", "............/JJJJJJJJJJJJ/XXXXJJXXXXXX/XXXXXXXXXXXX")]
    // A crate on a ledge that can be jumped through.
    [InlineData("..q........./abbbbbbbbbbc/............/kkkkkkkkkkkk", "..J........./JJJJJJJJJJJJ/............/XXXXXXXXXXXX")]
    public void ThickPlatformsAreNoMistake(string art, string collision) => Assert.DoesNotContain("inside terrain", Cli.Run("check", Map(("Art", art), ("Coll", collision))));

    [Theory]
    [InlineData("--columns 3 --at 4", "9,1", "  1: 9")]
    [InlineData("--rows 2 --at 1", "4,3", "  3: 4")]
    public void ListsWhatIsNewAfterAnInsert(string where, string at, string line)
    {
        Edit("insert", map, where);
        Assert.StartsWith($"new since {map}: 0 cells", Check(edited));
        Cli.Run("set", edited, edited, "--layer", "Collision", "--at", at, "--type", "SolidCollision");
        Assert.Contains($": 1 cells; ", Check(edited));
        Assert.Contains($"collision without terrain: 1 cells\n{line}\n", Check(edited));
    }

    [Fact]
    public void MatchesColumnsAndRowsInsertedTogether()
    {
        Edit("insert", map, "--columns 3 --at 4");
        Cli.Run("insert", edited, edited, "--rows", "2", "--at", "2");
        Assert.StartsWith($"new since {map}: 0 cells", Check(edited));
        Cli.Run("set", edited, edited, "--layer", "Collision", "--at", "2,9", "--clear");
        Assert.Contains("terrain without collision: 1 cells", Check(edited));
    }

    [Theory]
    // The wall ends at the insert, so the new cells continue only what is left of it.
    [InlineData("XX....../", "--columns 1 --at 2", "")]
    // The columns differ only in where their wall is.
    [InlineData("X......./.X....../", "--columns 1 --at 1", "--rows 1 --at 5")]
    public void NewCellsThatContinueAnOldWallAreNotNew(string wall, string first, string second)
    {
        var rows = 8 - wall.Count(c => c == '/');
        var old = Map(("Ground", string.Concat(Enumerable.Repeat("~~~~~~~~/", 8)) + "kkkkkkkk"), ("Collision", wall + string.Concat(Enumerable.Repeat("......../", rows)) + "XXXXXXXX"));
        Edit("insert", old, first);
        if (second != "")
        {
            Cli.Run(["insert", edited, edited, .. second.Split(' ')]);
            Cli.Run("set", edited, edited, "--layer", "Collision", "--at", "1,0", "--type", "SolidCollision");
        }
        Assert.StartsWith($"new since {old}: 0 cells", Cli.Run("check", edited, "--against", old));
    }
}

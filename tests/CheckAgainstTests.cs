using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class CheckAgainstTests : LetterMaps
{
    // Ground k has collision, but not at 6,3. At the top is an invisible wall.
    readonly string map = Map(("Ground", "~~~~~~~~/~~~~~~~~/~~~~~~~~/~~~~~~~~/~~~~~~~~/~~~~~~~~/~~c~~d~~/kkkkkkkk"), ("Collision", "XXXXXXXX/......../......../......../......../......../......../XXXXXX.X"));

    string Check(string changed) => Cli.Run("check", changed, "--against", map);

    [Fact]
    public void ListsNothingThatWasThere() => Assert.StartsWith($"new since {map}: 0 cells; 9 others were like this before, or continue what was\ncollision rule", Check(map));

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
}

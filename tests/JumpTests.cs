using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

/// <summary>What check says about steps and gaps. The maps have only collision: X solid, J one-way, L a ladder, w and x slopes up and down.</summary>
public class JumpTests : LetterMaps
{
    static readonly string Set = Path.GetFileNameWithoutExtension(Write("""
        <tileset name="x" tilewidth="2" tileheight="2" tilecount="32" columns="2"><image source="art.png" width="4" height="64"/>
        <tile id="11" type="WaterCollision"/><tile id="12" type="Vine"/>
        <tile id="13" type="SolidCollision"/><tile id="14" type="JumpThroughCollision"/><tile id="15" type="Ladder"/>
        <tile id="20" type="SolidCollision"><objectgroup><object id="1" x="0" y="0"><polygon points="0,2 2,0 2,2"/></object></objectgroup></tile>
        <tile id="21" type="SolidCollision"><objectgroup><object id="1" x="0" y="0"><polygon points="0,0 2,2 0,2"/></object></objectgroup></tile>
        <tile id="22" type="SolidCollision"><objectgroup><object id="1" x="0" y="1" width="2" height="1"/></objectgroup></tile></tileset>
        """, ".tsx"));

    static string Check(string rows, string options = "") => Cli.Run(["check", MapWith(Set, ("Coll", rows)), .. Text.SplitWords(options)]).ReplaceLineEndings("\n");

    [Theory]
    // A wall, from both sides, and one with nothing in the way.
    [InlineData("......../...XX.../...XX.../XXXXXXXX", "2 cells, from 2,2 to 3,0; from 5,2 to 4,0")]
    [InlineData("......../......../XXXXXXXX/XXXXXXXX", "none")]
    // Half a cell.
    [InlineData("......../......../...yy.../XXXXXXXX", "0.5 cells, from 2,2 to 3,2; from 5,2 to 4,2")]
    // A slope can be walked up, so only the other side is a step.
    [InlineData("........./...wXX.../..wXXX.../XXXXXXXXX", "2 cells, from 6,2 to 5,0")]
    // A roof that is too low to stand on, and a wall that goes up to the roof.
    [InlineData("XXXXXXXX/...XX.../...XX.../XXXXXXXX", "none")]
    // A pit with a floor has to be left again.
    [InlineData("......../......../XXX..XXX/XXX..XXX/XXX..XXX/XXXXXXXX", "3 cells, from 3,4 to 2,1; from 4,4 to 5,1")]
    // Over a pit.
    [InlineData("......../......../.....XXX/XXX..XXX", "1 cell, from 2,2 to 5,1")]
    public void NamesTheHighestStep(string rows, string step) => Assert.Contains($"\nhighest step up: {step}\n", Check(rows));

    [Theory]
    // One-way and solid platforms, which make two steps of one.
    [InlineData("........../......XXXX/......XXXX/...JJ.XXXX/......XXXX/XXXXXXXXXX", "2 cells, from 5,4 to 6,0 (4 without platforms, ladders or a way around)")]
    [InlineData("........../......XXXX/......XXXX/...XX.XXXX/......XXXX/XXXXXXXXXX", "2 cells, from 5,4 to 6,0 (4 without platforms, ladders or a way around)")]
    // It is farther away than the jump is high.
    [InlineData("........../......XXXX/......XXXX/JJ....XXXX/......XXXX/XXXXXXXXXX", "4 cells, from 5,4 to 6,0")]
    // A ladder, one that ends below the top, and one that begins above the ground.
    [InlineData("........../..L...XXXX/.....LXXXX/.....LXXXX/.....LXXXX/XXXXXXXXXX", "1 cell, from 5,4 to 6,0 (4 without platforms, ladders or a way around)")]
    [InlineData("........../.....LXXXX/.....LXXXX/.....LXXXX/.....LXXXX/XXXXXXXXXX", "none")]
    [InlineData("........../.....LXXXX/.....LXXXX/.....XXXXX/XXXXXXXXXX", "1 cell, from 4,3 to 5,2")]
    // Stairs up to the wall from behind.
    [InlineData("............/............/......XX..../......XXX.../......XXXX../XXXXXXXXXXXX", "3 cells, from 5,4 to 6,1")]
    public void APlatformOrLadderMakesItLower(string rows, string step) => Assert.Contains($"\nhighest step up: {step}\n", Check(rows));

    [Theory]
    [InlineData("........../........../XXX....XXX", "4 cells, from 2,1 to 7,1")]
    // Nothing is on the other side of a pit at the map's edge.
    [InlineData("........../........../..XXXXXX..", "none")]
    // With a floor it isn't a gap.
    [InlineData("........../XXX....XXX/XXXXXXXXXX", "none")]
    // The wider of two, and a platform over one, below and above the ground.
    [InlineData("............/............/XXX..XX...XX", "3 cells, from 6,1 to 10,1")]
    [InlineData("............/............/XXX..J..XXXX", "2 cells, from 2,1 to 5,1; from 5,1 to 8,1")]
    [InlineData("............/............/.....J....../XXX.....XXXX", "2 cells, from 5,1 to 2,2; from 5,1 to 8,2")]
    // The other side is higher.
    [InlineData("........../........../.......XXX/XXX....XXX", "4 cells, from 2,2 to 7,1")]
    // A slope ends at the edge.
    [InlineData("........../........../XXx...XXXX", "3 cells, from 2,2 to 6,1")]
    public void NamesTheWidestGap(string rows, string gap) => Assert.Contains($"\nwidest gap: {gap}\n", Check(rows));

    [Fact]
    public void ListsWhatIsBeyondALimit()
    {
        const string rows = "................/.....XX........./.....XX....XX.../XX...XX....XX..X/XXXXXXXXXXXXXXXX";
        var output = Check(rows, "--max-step 1 --max-gap 2");
        Assert.Contains("\nhighest step up: 3 cells, from 4,3 to 5,0; from 7,3 to 6,0\nsteps up higher than 1 cell: 4\n  3 cells, from 4,3 to 5,0\n  3 cells, from 7,3 to 6,0\n  2 cells, from 10,3 to 11,1\n  2 cells, from 13,3 to 12,1\nwidest gap: none\ngaps wider than 2 cells: 0\n", output);
        Assert.Contains("steps up higher than 3 cells: 0\n", Check(rows, "--max-step 3"));
        Assert.Contains("gaps wider than 2.5 cells: 1\n  3 cells, from 1,0 to 5,0\n", Check("......../XX...XXX", "--max-gap 2.5"));
        Assert.Contains("highest step up: 2 cells, from 10,3 to 11,1; from 13,3 to 12,1\n", Check(rows, "--box 9,0,7,5"));
        Assert.Contains("--max-step takes a number of cells: high", Assert.Throws<CliError>(() => Check(rows, "--max-step high")).Message);
    }

    [Fact]
    public void AWallAtTheMapsSideIsNoStep()
    {
        var output = Check("......../X......./X.....XX/X.....XX/XXXXXXXX");
        Assert.Contains("\nhighest step up: 2 cells, from 5,3 to 6,1\n", output.Replace("X", ""));
        Assert.Contains("  not counted as steps: the walls at the map's sides, up to 0,0\n", output);
        // Ground that goes on to the side is one.
        Assert.Contains("\nhighest step up: 2 cells, from 3,3 to 4,1\n", Check("......../......../....XXXX/....XXXX/XXXXXXXX"));
    }

    [Fact]
    public void ReadsWhatATypeIsFromItsNameOrTheOption()
    {
        // k is water over the pit, and ~ a vine.
        const string rows = "........../......XXXX/.....~XXXX/.....~XXXX/XX...XXXXX/XXkkkXXXXX";
        var output = Check(rows);
        Assert.Contains("\nwidest gap: 3 cells, from 1,3 to 5,3\n  read as ground: SolidCollision; not counted: WaterCollision\n", output);
        Assert.Contains("\nhighest step up: 3 cells, from 5,3 to 6,0\n", output);
        output = Check(rows, "--as Vine=ladder --as WaterCollision=ground");
        Assert.Contains("\nwidest gap: none\n  read as ground: SolidCollision, WaterCollision; ladder: Vine\n", output);
        Assert.Contains("\nhighest step up: 1 cell, from ", output);
        Assert.Contains("--as takes <type>=ground, one-way, ladder or none", Assert.Throws<CliError>(() => Check(rows, "--as Vine")).Message);
        Assert.Contains("no tile has type Rope", Assert.Throws<CliError>(() => Check(rows, "--as Rope=ladder")).Message);
        // The most common collision is the ground, whatever its name.
        Assert.Contains("\nwidest gap: 2 cells, from 1,0 to 4,0\n  read as ground: WaterCollision\n", Check("....../kk..kk"));
    }
}

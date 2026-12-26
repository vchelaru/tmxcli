using Xunit;
using static TmxCli.Tests.TestFiles;

namespace TmxCli.Tests;

public class InsertTests : LetterMaps
{
    [Fact]
    public void ContinuesThePatternOfEachLayerAndMovesWhatIsBeyond()
    {
        var map = Map(("Ground", "ababababab/kkkkkkkkkk/kkkkkkkkkk"), ("Deco", "........c./........../s........."), ("Collision", "........../XXXXXXXXXX/.........."));
        File.WriteAllText(map, File.ReadAllText(map).Replace("</map>", " <objectgroup id=\"7\" name=\"O\"><object id=\"3\" x=\"2\" y=\"2\"><point/></object><object id=\"4\" x=\"16.5\" y=\"2\"><point/></object><object id=\"5\" x=\"7\" y=\"2\" width=\"4\" height=\"2\"/></objectgroup>\n</map>"));
        Edit("insert", map, "--columns 4 --at 4");
        Assert.Equal("ababababababab/kkkkkkkkkkkkkk/kkkkkkkkkkkkkk", Rows(edited, "Ground"));
        Assert.Equal("............c./............../s.............", Rows(edited, "Deco"));
        Assert.Equal("............../XXXXXXXXXXXXXX/..............", Rows(edited, "Collision"));
        Assert.Contains("id=\"3\" x=\"2\"", Bytes(edited));
        Assert.Contains("id=\"4\" x=\"24.5\"", Bytes(edited));
        Assert.Contains("1 of 3 objects moved along\nobjects that cross the place stay where they are: 5", output);
        Assert.DoesNotContain("couldn't", output);
        Assert.Contains("width=\"14\" height=\"3\" tilewidth", Bytes(edited));
    }

    [Fact]
    public void InsertsRows()
    {
        Edit("insert", Map(("Ground", "ab/de/ab/de/ab/de"), ("Collision", "X./X./X./X./X./X.")), "--rows 2 --at 2");
        Assert.Equal("ab/de/ab/de/ab/de/ab/de", Rows(edited, "Ground"));
        Assert.Equal("X./X./X./X./X./X./X./X.", Rows(edited, "Collision"));
    }

    [Fact]
    public void SaysWhenAPatternDoesntLineUp()
    {
        Edit("insert", Map(("Ground", "ababababab/kkkkkkkkkk")), "--columns 3 --at 4");
        Assert.Contains("repeats every 2 columns; insert a multiple of 2 instead:\n  Ground rows 0", output);
    }

    [Fact]
    public void SaysWhichCellsItCantContinueAndWhereItCould()
    {
        Edit("insert", Map(("Ground", "kkkkkkkkkkkk"), ("Deco", "..ab........")), "--columns 2 --at 3");
        Assert.Equal("..a..b........", Rows(edited, "Deco"));
        Assert.Contains("  Deco rows 0", output);
        Assert.Contains("--at 2 would continue everything", output);
    }

    [Fact]
    public void WhereSomethingEndsAllLayersFollowTheSameSide()
    {
        // Road q and its collision end where grass k begins.
        Edit("insert", Map(("Ground", "kkkkqqqq/kkkkqqqq"), ("Collision", "XXXX..../XXXX....")), "--columns 2 --at 4");
        Assert.Equal("kkkkkkqqqq/kkkkkkqqqq", Rows(edited, "Ground"));
        Assert.Equal("XXXXXX..../XXXXXX....", Rows(edited, "Collision"));
        Assert.Contains("something ends at 4 in these; the new cells continue what is before it", output);
    }

    [Fact]
    public void WhatIsCommonAFewCellsAwayIsNotPutIntoARoad()
    {
        // The road ab has some odd tiles beside the place, and grass k starts five cells after it.
        const string Before = "ababababacabcbad", After = "abaeakkkkkkkkkkk";
        // In the other rows only what is after the place can go on.
        const string Mixed = "kabcdefghikqpst~", Sand = "zzzzzzzzzzzzzzzz";
        Edit("insert", Map(("Ground", $"{Before}{After}/{Mixed}{Sand}/{Mixed}{Sand}")), "--columns 4 --at 16");
        Assert.Equal($"{Before}abab{After}/{Mixed}zzzz{Sand}/{Mixed}zzzz{Sand}", Rows(edited, "Ground"));
        // At 16 the road would follow the other side than the rest, so that isn't recommended.
        Edit("insert", Map(("Ground", $"{Before}{After}/{Mixed}{Sand}/{Mixed}{Sand}")), "--columns 4 --at 12");
        Assert.DoesNotContain("--at 16 ", output);
        // Neither side goes on here, which the first lines say. They aren't among those that only lack something.
        Edit("insert", Map(("Ground", "kabcdefghikqpstk" )), "--columns 9 --at 8");
        Assert.StartsWith("couldn't continue these", output.Split('\n')[1]);
        Assert.DoesNotContain("lack", output);
    }

    [Fact]
    public void KeepsOddTilesOutOfTheNewGround()
    {
        Edit("insert", Map(("Ground", "kkkskkktkkkukkkk")), "--columns 3 --at 4");
        Assert.Equal("kkkskkkkkktkkkukkkk", Rows(edited, "Ground"));
    }

    [Fact]
    public void TwoKindsOfGroundThatMeetAreNotOnePattern()
    {
        Edit("insert", Map(("Ground", "kkkkskkkqqqqqqqq")), "--columns 2 --at 8");
        Assert.Equal("kkkkskkkkkqqqqqqqq", Rows(edited, "Ground"));
        Assert.Contains("something ends at 8 in these", output);
    }

    [Fact]
    public void ExtendsTheMapAtItsEnd()
    {
        Edit("insert", Map(("Ground", "kkqqabab")), "--columns 3 --at 8");
        Assert.Equal("kkqqabababa", Rows(edited, "Ground"));
        Assert.Contains("--columns takes a whole number from 1", Error("insert", edited, "--columns 0 --at 1"));
        Assert.Contains("--at takes a whole number from 0 to 11", Error("insert", edited, "--columns 1 --at 12"));
    }

    [Fact]
    public void MarksThatRepeatGoOnEvenWhenSomethingInterruptsThemFurtherOn()
    {
        Edit("insert", Map(("Ground", "baaabaaabaaaccccbaaabaaa")), "--columns 8 --at 10");
        Assert.Equal("baaabaaabaaabaaabaaaccccbaaabaaa", Rows(edited, "Ground"));
        Assert.DoesNotContain("lack", output);
    }

    [Fact]
    public void ListsTheLinesWhoseNewCellsLackWhatIsOnBothSides()
    {
        Edit("insert", Map(("Ground", "kkkkkkkkkkkk/kkbkkkkkkbkk/kkkkkkkkkkkk/kkbkkkkkkkkk")), "--columns 2 --at 6");
        Assert.Contains($"the new columns lack tiles that are on both sides of them in these rows; copy them in if they should go on:\n  Ground rows 1: ", output);
        // That is right as it is, unless more of them are wanted.
        Assert.StartsWith("nothing needs to be fixed", output.Split('\n')[1]);
        Edit("insert", Map(("Ground", "kkkkkkkkkkkk")), "--columns 2 --at 6");
        Assert.DoesNotContain("nothing needs", output);
    }

    [Fact]
    public void SaysWhichPatchItGoesThroughAndSuggestsAPlaceThatGoesThroughNone()
    {
        Edit("insert", Map(("Ground", "kkkkkkkkkkabcdekkkkkkkkkkkkkkkkkkkkkkkkk/kkkkkkkkkkfghipkkkkkkkkkkkkkkkkkkkkkkkkk")), "--columns 2 --at 12");
        Assert.Contains("go through these, which are longer now; look at them, or insert somewhere else:\n  Ground 10,0,5,2", output);
        Assert.DoesNotContain("nothing needs", output);
        Assert.Contains("--at 10 would continue everything and neither go through a thing or patch nor repeat one", output);
    }

    [Fact]
    public void SaysWhatEndsThereAndIsRepeatedAndSuggestsABetterPlaceFirst()
    {
        // At 13 the bush abb/fgg ends, and its end would be repeated.
        var map = Map(("Deco", "..........abb.........................../..........fgg..........................."));
        Edit("insert", map, "--columns 2 --at 13");
        Assert.Equal("--at 14 would continue everything and neither go through a thing or patch nor repeat one", output.Split('\n')[1]);
        Assert.Contains("these end at 13 and the new columns repeat their end; insert somewhere else, or clear it away:\n  Deco 10,0,3,2", output);
        Edit("insert", map, "--columns 2 --at 14");
        Assert.DoesNotContain("repeat", output);
    }

    [Fact]
    public void AFenceCanBeLongerWithoutBeingCut()
    {
        Edit("insert", Map(("Deco", "....................../....abababab........../......................")), "--columns 2 --at 8");
        Assert.DoesNotContain("go through", output);
        Assert.Contains("....ababababab....", Rows(edited, "Deco"));
    }

    [Fact]
    public void WallsAtBothSidesOfAWideMapAreNotMissingInTheMiddle()
    {
        var row = "X" + new string('.', 40) + "X";
        Edit("insert", Map(("Ground", row)), "--columns 40 --at 20");
        Assert.DoesNotContain("lack", output);
    }

    [Fact]
    public void WhatGoesFromEdgeToEdgeIsNotAThing()
    {
        Edit("insert", Map(("Deco", "........../stuvwxyz01/..........")), "--columns 2 --at 5");
        Assert.DoesNotContain("go through", output);
    }
}

using System.Collections.Generic;
using Xunit;
using ZonkGameCore.FSM;

namespace ZonkGame.FSM.Tests;

public class DiceCombinationTests
{
    [Fact]
    public void CalculateScore_FullStreet()
    {
        var score = DicesCombinationsExtension.CalculateScore([1,2,3,4,5,6]);
        Assert.Equal(1500, score);
    }

    [Fact]
    public void CalculateScore_SemiStreetWithoutSix()
    {
        var score = DicesCombinationsExtension.CalculateScore([1,2,3,4,5]);
        Assert.Equal(500, score);
    }

    [Fact]
    public void CalculateScore_SemiStreetWithoutOne()
    {
        var score = DicesCombinationsExtension.CalculateScore([2,3,4,5,6]);
        Assert.Equal(750, score);
    }

    [Fact]
    public void CalculateScore_TripleOnes()
    {
        var score = DicesCombinationsExtension.CalculateScore([1,1,1]);
        Assert.Equal(1000, score);
    }

    [Fact]
    public void CalculateScore_FourTwos()
    {
        var score = DicesCombinationsExtension.CalculateScore([2,2,2,2]);
        Assert.Equal(400, score);
    }

    [Fact]
    public void CalculateScore_SingleOneAndFive()
    {
        var score = DicesCombinationsExtension.CalculateScore([1,5]);
        Assert.Equal(150, score);
    }

    [Theory]
    [InlineData(new[] { 1, 2, 3, 4, 5, 5 }, 550)]
    [InlineData(new[] { 1, 1, 2, 3, 4, 5 }, 600)]
    [InlineData(new[] { 2, 3, 4, 5, 5, 6 }, 800)]
    [InlineData(new[] { 2, 2, 2, 3, 3, 3 }, 500)]
    [InlineData(new[] { 1, 1, 1, 5 }, 1050)]
    [InlineData(new[] { 1, 1, 1, 1, 1, 1 }, 8000)]
    [InlineData(new[] { 5, 5, 5, 5, 5 }, 2000)]
    public void CalculateScore_SeveralCombinations(int[] dice, int expected)
    {
        Assert.Equal(expected, DicesCombinationsExtension.CalculateScore(dice));
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 2 })]
    [InlineData(new[] { 1, 2 })]
    [InlineData(new[] { 3, 3 })]
    [InlineData(new[] { 2, 3, 4, 5, 6, 6 })]
    [InlineData(new[] { 1, 2, 3, 4, 4, 5 })]
    [InlineData(new[] { 0 })]
    [InlineData(new[] { 7, 7, 7 })]
    public void HasValidCombos_RejectsDiceThatDoNotScore(int[] dice)
    {
        Assert.False(dice.HasValidCombos());
        Assert.Equal(0, DicesCombinationsExtension.CalculateScore(dice));
    }

    [Theory]
    [InlineData(new[] { 1, 5 })]
    [InlineData(new[] { 2, 2, 2, 5 })]
    [InlineData(new[] { 1, 2, 3, 4, 5, 5 })]
    public void HasValidCombos_AcceptsSeveralCombinations(int[] dice)
    {
        Assert.True(dice.HasValidCombos());
    }

    [Fact]
    public void GetValidCombinations_OffersCombinationsTogether()
    {
        int[] roll = [5, 2, 1, 3];
        List<int[]> expected = [[1, 5], [1], [5]];

        Assert.Equal(expected, roll.GetValidCombinations());
    }

    [Fact]
    public void GetValidCombinations_OffersAllSixDice()
    {
        int[] roll = [2, 3, 2, 3, 2, 3];
        List<int[]> expected = [[2, 2, 2, 3, 3, 3], [3, 3, 3], [2, 2, 2]];

        Assert.Equal(expected, roll.GetValidCombinations());
    }

    [Fact]
    public void GetValidCombinations_EmptyForFailedRoll()
    {
        int[] roll = [2, 2, 3, 4, 6, 6];

        Assert.Empty(roll.GetValidCombinations());
    }

    [Theory]
    [InlineData(new[] { 1, 5 }, true)]
    [InlineData(new[] { 5, 1 }, true)]
    [InlineData(new[] { 1, 1 }, false)]
    [InlineData(new[] { 6 }, false)]
    public void IsTakenFromRoll_ChecksRepeats(int[] selected, bool expected)
    {
        int[] roll = [1, 2, 5, 5];

        Assert.Equal(expected, selected.IsTakenFromRoll(roll));
    }
}

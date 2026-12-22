using ZonkGame.DB.Enum;
using ZonkGameCore.Context;
using ZonkGameCore.FSM;
using ZonkGameCore.Model;

namespace ZonkGame.FSM.Tests;

public class OpeningRollTests
{
    [Theory]
    [InlineData(new[] { 6, 5, 1, 4, 4, 3 }, 0)]
    [InlineData(new[] { 1, 1, 1, 1, 1, 2 }, 1)]
    public void LargerSumGoesFirst(int[] dice, int winner)
    {
        var roll = new OpeningRoll(FromList(dice));

        Assert.Equal(winner, roll.WinnerIndex);
        Assert.Single(roll.Throws);
    }

    [Fact]
    public void EqualSumsAreThrownAgain()
    {
        // 10 and 10, then 3 and 18
        var roll = new OpeningRoll(FromList([6, 3, 1, 4, 4, 2, 1, 1, 1, 6, 6, 6]));

        Assert.Equal(1, roll.WinnerIndex);
        Assert.Equal(2, roll.Throws.Count);
        Assert.Equal(new[] { 4, 4, 2 }, roll.Throws[0].Second);
        Assert.Equal(new[] { 1, 1, 1 }, roll.Throws[1].First);
    }

    [Fact]
    public void NewGameTellsWhoGoesFirst()
    {
        for (int i = 0; i < 100; i++)
        {
            var context = new GameContext(3000,
            [
                new InputPlayerModel("p1", new StubInputHandler(), PlayerTypeEnum.RealPlayer, null),
                new InputPlayerModel("p2", new StubInputHandler(), PlayerTypeEnum.AIAgent, null)
            ], Guid.NewGuid());

            var events = GameRunner.GetOpeningEvents(context);

            var last = events[^1];
            var best = events[^3..^1].MaxBy(e => e.Dice.Sum())!;
            Assert.Equal(GameEventType.FirstPlayerChosen, last.Type);
            Assert.Equal(best.PlayerId, last.PlayerId);
            Assert.Equal(context.CurrentPlayer.PlayerId, last.PlayerId);
            Assert.All(events[..^1], e => Assert.Equal(GameEventType.OpeningRolled, e.Type));
        }
    }

    private static Func<int> FromList(int[] dice)
    {
        var next = 0;
        return () => dice[next++];
    }
}

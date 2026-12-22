using System.Text.Json;
using ZonkGameCore.FSM;

namespace ZonkGame.FSM.Tests;

/// <summary>
/// Compares the rules with the Python simulator used to train the model.
/// The expected scores are written by ZonkGame.AI/scripts/export_dice_rules.py
/// </summary>
public class SimulatorRulesTests
{
    private static readonly Dictionary<string, int> _expectedScores = LoadExpectedScores();

    [Fact]
    public void Fixture_ContainsEveryRoll()
    {
        // Distinct rolls of one to six dice: 6 + 21 + 56 + 126 + 252 + 462
        Assert.Equal(923, _expectedScores.Count);
    }

    [Fact]
    public void CalculateScore_MatchesSimulator()
    {
        var mismatches = _expectedScores
            .Select(x => (Dice: x.Key, Expected: x.Value, Actual: DicesCombinationsExtension.CalculateScore(ToDice(x.Key))))
            .Where(x => x.Expected != x.Actual)
            .ToList();

        Assert.Empty(mismatches);
    }

    [Fact]
    public void GetValidCombinations_MatchesSimulator()
    {
        foreach (var roll in _expectedScores.Keys)
        {
            var expected = GetSubsets(roll).Where(x => _expectedScores[x] > 0).Order();
            var actual = ToDice(roll)
                .GetValidCombinations()
                .Select(x => string.Concat(x.Order()))
                .Order();

            Assert.Equal(expected, actual);
        }
    }

    /// <summary>
    /// Every distinct non-empty subset of the dice, in ascending order inside the subset
    /// </summary>
    private static HashSet<string> GetSubsets(string dice)
    {
        var subsets = new HashSet<string>();
        for (var mask = 1; mask < 1 << dice.Length; mask++)
        {
            subsets.Add(string.Concat(dice.Where((_, index) => (mask & (1 << index)) != 0)));
        }

        return subsets;
    }

    private static int[] ToDice(string dice) => [.. dice.Select(x => x - '0')];

    private static Dictionary<string, int> LoadExpectedScores()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "dice_rules.json");

        return JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(path))
            ?? throw new InvalidOperationException($"No scores in {path}");
    }
}

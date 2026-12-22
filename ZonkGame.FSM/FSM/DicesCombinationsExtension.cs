namespace ZonkGameCore.FSM
{
    public static class DicesCombinationsExtension
    {
        private const int FacesCount = 6;

        /// <summary> Semi-straight without 6 </summary>
        public static readonly int[] semiStreetComboWithoutSix = [1, 2, 3, 4, 5];

        /// <summary> Semi-straight without 1 </summary>
        public static readonly int[] semiStreetComboWithoutOne = [2, 3, 4, 5, 6];

        /// <summary> straight </summary>
        public static readonly int[] fullStreetCombo = [1, 2, 3, 4, 5, 6];

        /// <summary>Straights and their scores</summary>
        private static readonly (int[] Dice, int Score)[] _streets =
        [
            (fullStreetCombo, 1500),
            (semiStreetComboWithoutSix, 500),
            (semiStreetComboWithoutOne, 750)
        ];

        /// <summary>
        /// Checks that the dice are not empty and that every one of them is part of a scoring combination
        /// </summary>
        /// <param name="dice">Dice in play</param>
        /// <returns>Are the dice in play valid?</returns>
        public static bool HasValidCombos(this IEnumerable<int> dice)
        {
            return CalculateScore(dice) > 0;
        }

        /// <summary>
        /// Checks that all selected dice are present in the roll, taking repeats into account
        /// </summary>
        /// <param name="selectedDice">Dice selected by the player</param>
        /// <param name="roll">Thrown dice</param>
        /// <returns>Could the dice be taken from this roll?</returns>
        public static bool IsTakenFromRoll(this IEnumerable<int> selectedDice, IEnumerable<int> roll)
        {
            var available = roll.ToList();

            return selectedDice.All(available.Remove);
        }

        /// <summary>
        /// Getting every set of dice that can be set aside from the roll,
        /// including several combinations taken at once. The most expensive sets come first
        /// </summary>
        /// <param name="dice">Thrown dice</param>
        /// <returns>List of combinations</returns>
        public static List<int[]> GetValidCombinations(this IEnumerable<int> dice)
        {
            // Every distinct subset of the roll, starting with the empty one
            List<int[]> subsets = [[]];
            foreach (var group in dice.GroupBy(x => x).OrderBy(g => g.Key))
            {
                subsets = [.. subsets.SelectMany(subset => Enumerable
                    .Range(0, group.Count() + 1)
                    .Select(count => subset.Concat(Enumerable.Repeat(group.Key, count)).ToArray()))];
            }

            return [.. subsets
                .Select(subset => (Dice: subset, Score: CalculateScore(subset)))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Dice.Length)
                .Select(x => x.Dice)];
        }

        /// <summary>
        /// Calculating the player's score. If the dice can be split into combinations
        /// in several ways, the most expensive one is counted
        /// </summary>
        /// <param name="dices">dice set aside</param>
        /// <returns>Score for the selected dice, 0 if at least one of them does not score</returns>
        public static int CalculateScore(IEnumerable<int> dices)
        {
            var counts = new int[FacesCount + 1];
            foreach (var die in dices)
            {
                if (die < 1 || die > FacesCount)
                    return 0;

                counts[die]++;
            }

            var bestScore = CalculateGroupsScore(counts) ?? 0;

            // No more than one straight fits into six dice
            foreach (var (street, streetScore) in _streets)
            {
                if (!street.All(die => counts[die] > 0))
                    continue;

                var rest = (int[])counts.Clone();
                foreach (var die in street)
                    rest[die]--;

                // The dice left after the straight must also score
                if (CalculateGroupsScore(rest) is int restScore)
                    bestScore = Math.Max(bestScore, streetScore + restScore);
            }

            return bestScore;
        }

        /// <summary>
        /// Calculating the score without straights: three or more of a kind, single ones and fives
        /// </summary>
        /// <param name="counts">Number of dice for each face, the index is the face</param>
        /// <returns>Score, null if there are dice that do not score</returns>
        private static int? CalculateGroupsScore(int[] counts)
        {
            int score = 0;
            for (int die = 1; die <= FacesCount; die++)
            {
                int count = counts[die];

                if (count >= 3)
                    // Each die after the third doubles the score
                    score += (die == 1 ? 1000 : die * 100) << (count - 3);
                else if (die == 1)
                    score += count * 100;
                else if (die == 5)
                    score += count * 50;
                else if (count > 0)
                    return null;
            }

            return score;
        }
    }
}

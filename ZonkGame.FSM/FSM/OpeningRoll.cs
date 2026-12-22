namespace ZonkGameCore.FSM
{
    /// <summary>
    /// The throw before the game: each of two players throws three dice, the larger sum goes first.
    /// Equal sums are thrown again
    /// </summary>
    public class OpeningRoll
    {
        /// <summary>How many dice each player throws</summary>
        public const int DiceCount = 3;

        /// <summary>Dice of both players for every throw, only the last one has different sums</summary>
        public IReadOnlyList<(int[] First, int[] Second)> Throws { get; }

        /// <summary>Who goes first: 0 or 1, in the order the players were given</summary>
        public int WinnerIndex { get; }

        /// <param name="rollDie">Gives a random value of one die, from 1 to 6</param>
        public OpeningRoll(Func<int> rollDie)
        {
            int[] ThrowDice() => [.. Enumerable.Range(0, DiceCount).Select(_ => rollDie())];

            List<(int[] First, int[] Second)> throws = [];
            int difference;
            do
            {
                var pair = (First: ThrowDice(), Second: ThrowDice());
                throws.Add(pair);
                difference = pair.First.Sum() - pair.Second.Sum();
            }
            while (difference == 0);

            Throws = throws;
            WinnerIndex = difference > 0 ? 0 : 1;
        }
    }
}

using System.Text.Json.Serialization;

namespace ZonkGameCore.Model
{
    /// <summary>
    /// What happened in the game
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter<GameEventType>))]
    public enum GameEventType
    {
        /// <summary>
        /// The player threw three dice for the first turn. The events come in pairs, one for each player,
        /// a new pair follows equal sums. Only a new game has them
        /// </summary>
        OpeningRolled,
        /// <summary>The player has the larger sum and goes first</summary>
        FirstPlayerChosen,
        /// <summary>The player starts the turn</summary>
        TurnStarted,
        /// <summary>The player threw the dice</summary>
        DiceRolled,
        /// <summary>Nothing in the throw scores, the points of the turn are lost</summary>
        TurnFailed,
        /// <summary>The player set dice aside</summary>
        DiceSelected,
        /// <summary>The player decided to throw again</summary>
        TurnContinued,
        /// <summary>The player decided to take the points</summary>
        TurnStopped,
        /// <summary>The turn is over, the total score is updated</summary>
        TurnEnded,
        /// <summary>The player gave up, the opponent wins</summary>
        Surrendered,
        /// <summary>The player won the game</summary>
        GameOver
    }

    /// <summary>
    /// One event of the game, the scores are given after the event
    /// </summary>
    /// <param name="Type">What happened</param>
    /// <param name="PlayerId">Whose event it is</param>
    /// <param name="PlayerName">The name of that player</param>
    /// <param name="Dice">Thrown dice or dice set aside, empty for other events</param>
    /// <param name="TurnScore">Points of the turn</param>
    /// <param name="TotalScore">Points of the game, without the current turn</param>
    /// <param name="RemainingDice">How many dice the next throw has</param>
    public record GameEvent(
        GameEventType Type,
        Guid PlayerId,
        string PlayerName,
        int[] Dice,
        int TurnScore,
        int TotalScore,
        int RemainingDice);
}

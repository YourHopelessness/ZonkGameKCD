using System.Text.Json.Serialization;
using ZonkGameCore.Model;

namespace ZonkGameSignalR.Play
{
    /// <summary>
    /// What the game expects from the person
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter<ExpectedActionEnum>))]
    public enum ExpectedActionEnum
    {
        /// <summary>Nothing: the game is over or the opponent has not finished the move</summary>
        None,
        /// <summary>Set dice aside from the current roll</summary>
        SelectDice,
        /// <summary>Throw again or take the points</summary>
        Decide
    }

    /// <summary>
    /// One side of the table
    /// </summary>
    /// <param name="PlayerId">The player identifier</param>
    /// <param name="Name">The name of the player</param>
    /// <param name="TotalScore">Points of the game, without the current turn</param>
    /// <param name="TurnScore">Points of the current turn</param>
    /// <param name="RemainingDice">How many dice the next throw has</param>
    public record PlaySideResponse(Guid PlayerId, string Name, int TotalScore, int TurnScore, int RemainingDice);

    /// <summary>
    /// The game as the person sees it
    /// </summary>
    public class PlayStateResponse
    {
        /// <summary>Identifier of the game</summary>
        public required Guid GameId { get; init; }

        /// <summary>The score to win</summary>
        public required int TargetScore { get; init; }

        /// <summary>What the person has to do now</summary>
        public required ExpectedActionEnum ExpectedAction { get; init; }

        /// <summary>The person</summary>
        public required PlaySideResponse You { get; init; }

        /// <summary>The opponent</summary>
        public required PlaySideResponse Opponent { get; init; }

        /// <summary>The last throw</summary>
        public required int[] CurrentRoll { get; init; }

        /// <summary>Every set of dice that can be set aside now, the most expensive first</summary>
        public required List<int[]> AvailableCombinations { get; init; }

        /// <summary>The ending flag of the game</summary>
        public required bool IsGameOver { get; init; }

        /// <summary>The winner, empty while the game goes on or if it was stopped</summary>
        public required Guid? WinnerId { get; init; }

        /// <summary>The AI service did not answer in the middle of its move, resume the game later</summary>
        public required bool IsOpponentUnavailable { get; init; }

        /// <summary>The opponent is a person, so waiting for the opponent is a normal part of the game</summary>
        public required bool IsOpponentPerson { get; init; }

        /// <summary>The opponent has the game open now. Always true for the AI</summary>
        public required bool IsOpponentOnline { get; init; }

        /// <summary>
        /// What happened, in order: since the previous action,
        /// or after the event with the requested number in the answer of GetState
        /// </summary>
        public required List<GameEvent> Events { get; init; }

        /// <summary>
        /// How many events the whole game has. Pass it to GetState to get only the new ones
        /// </summary>
        public required int EventCount { get; init; }
    }
}

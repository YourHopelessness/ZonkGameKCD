using ZonkGame.DB.Enum;

namespace ZonkGameSignalR.Play
{
    /// <summary>
    /// The game of a person against the AI or another person. After every action the game goes on by itself
    /// until a person has to decide something again
    /// </summary>
    public interface IPlayService
    {
        /// <summary>Start a new game</summary>
        /// <param name="userId">The user who plays</param>
        /// <param name="playerName">The name to show</param>
        /// <param name="difficulty">How well the AI plays</param>
        /// <param name="targetScore">The score to win</param>
        Task<PlayStateResponse> NewGameAsync(
            Guid userId, string playerName, DifficultyEnum difficulty, int targetScore);

        /// <summary>Start a new game of two people</summary>
        /// <param name="userId">The user who gets the answer</param>
        /// <param name="playerName">The name of that user</param>
        /// <param name="opponentUserId">The other user</param>
        /// <param name="opponentName">The name of the other user</param>
        /// <param name="targetScore">The score to win</param>
        Task<PlayStateResponse> NewGameWithPersonAsync(
            Guid userId, string playerName, Guid opponentUserId, string opponentName, int targetScore);

        /// <summary>Get the game without changing it</summary>
        /// <param name="gameId">Identifier of the game</param>
        /// <param name="userId">The user who plays</param>
        /// <param name="after">
        /// How many events of the game the user has already seen, the later ones come in the answer.
        /// Without it the answer has no events
        /// </param>
        Task<PlayStateResponse> GetStateAsync(Guid gameId, Guid userId, int? after = null);

        /// <summary>Finish the interrupted move of the AI, if there is one</summary>
        Task<PlayStateResponse> ResumeAsync(Guid gameId, Guid userId);

        /// <summary>Set dice aside</summary>
        Task<PlayStateResponse> SelectDiceAsync(Guid gameId, Guid userId, List<int> dice);

        /// <summary>Throw again or take the points</summary>
        Task<PlayStateResponse> DecideAsync(Guid gameId, Guid userId, bool shouldContinue);

        /// <summary>Give up, the opponent wins</summary>
        Task<PlayStateResponse> SurrenderAsync(Guid gameId, Guid userId);
    }
}

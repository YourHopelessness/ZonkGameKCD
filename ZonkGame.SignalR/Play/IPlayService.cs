using ZonkGame.DB.Enum;

namespace ZonkGameSignalR.Play
{
    /// <summary>
    /// The game of a person against the AI. After every action the game goes on by itself
    /// until the person has to decide something again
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

        /// <summary>Get the game without changing it</summary>
        Task<PlayStateResponse> GetStateAsync(Guid gameId, Guid userId);

        /// <summary>Finish the interrupted move of the AI, if there is one</summary>
        Task<PlayStateResponse> ResumeAsync(Guid gameId, Guid userId);

        /// <summary>Set dice aside</summary>
        Task<PlayStateResponse> SelectDiceAsync(Guid gameId, Guid userId, List<int> dice);

        /// <summary>Throw again or take the points</summary>
        Task<PlayStateResponse> DecideAsync(Guid gameId, Guid userId, bool shouldContinue);
    }
}

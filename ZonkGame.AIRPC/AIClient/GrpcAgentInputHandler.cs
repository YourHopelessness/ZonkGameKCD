using Grpc.Core;
using Grpc.Net.Client;
using Zonk;
using ZonkGame.DB.Enum;
using ZonkGameCore.InputParams;
using ZonkGameCore.Model;

namespace ZonkGameAI.RPC.AIClient
{
    public class GrpcAgentInputHandler(GrpcChannel channel, DifficultyEnum difficulty) : IInputAsyncHandler
    {
        /// <summary>The model answers in milliseconds, a longer wait means that the service hangs</summary>
        private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

        private readonly ZonkService.ZonkServiceClient _serviceClient =
            new(channel);

        /// <summary>
        /// Requests selected dice from the gRPC agent.
        /// </summary>
        /// <param name="roll">Current roll values</param>
        /// <param name="turn">Scores and dice of the current turn</param>
        /// <param name="gameid">Game identifier</param>
        /// <param name="playerId">Player identifier</param>
        public async Task<IEnumerable<int>?> HandleSelectDiceInputAsync(IEnumerable<int> roll, TurnInfo turn, Guid gameid, Guid playerId)
        {
            var response = await _serviceClient.GetSelectedDicesAsync(
                new SelectedDicesRequest { GameId = gameid.ToString(), Dices = { roll }, Turn = CreateTurnState(turn) },
                deadline: DateTime.UtcNow + _timeout);

            return response.Dices.ToArray();
        }

        /// <summary>
        /// Requests continuation decision from the gRPC agent.
        /// </summary>
        /// <param name="turn">Scores and dice of the current turn</param>
        /// <param name="gameid">Game identifier</param>
        /// <param name="playerId">Player identifier</param>
        /// <returns>Whether the agent wants to continue the game</returns>
        public async Task<bool?> HandleShouldContinueGameInputAsync(TurnInfo turn, Guid gameid, Guid playerId)
        {
            var response = await _serviceClient.GetContinuationDecisionAsync(
                new ContinuationDecisionRequest { GameId = gameid.ToString(), Turn = CreateTurnState(turn) },
                deadline: DateTime.UtcNow + _timeout);

            return response.ContinueGame;
        }

        private TurnState CreateTurnState(TurnInfo turn) => new()
        {
            PlayerScore = turn.PlayerScore,
            OpponentScore = turn.OpponentScore,
            TurnScore = turn.TurnScore,
            RemainingDice = turn.RemainingDice,
            TargetScore = turn.TargetScore,
            Difficulty = difficulty switch
            {
                DifficultyEnum.Easy => Difficulty.Easy,
                DifficultyEnum.Medium => Difficulty.Medium,
                DifficultyEnum.Hard => Difficulty.Hard,
                _ => throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "Unknown difficulty")
            }
        };
    }
}

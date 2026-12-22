using Grpc.Core;
using Microsoft.AspNetCore.SignalR;
using System.Net;
using ZonkGame.DB.Entites.Zonk;
using ZonkGame.DB.Enum;
using ZonkGame.DB.Exceptions;
using ZonkGame.DB.Repositories.Interfaces;
using ZonkGameAI.RPC;
using ZonkGameAI.RPC.AIClient;
using ZonkGameApi.Hubs;
using ZonkGameCore.Context;
using ZonkGameCore.Exceptions;
using ZonkGameCore.FSM;
using ZonkGameCore.FSM.States;
using ZonkGameCore.InputHandler;
using ZonkGameCore.Model;
using ZonkGameCore.Observer;
using ZonkGameRedis.Services;
using ZonkGameSignalR.Play;

namespace ZonkGameApi.Services
{
    /// <inheritdoc cref="IPlayService" />
    public class PlayService(
        IGrpcChannelSingletone channel,
        IGameStateStore store,
        IGameRepository repository,
        IGameService gameService,
        IHubContext<ZonkGameHub, IZonkGameClient> hub,
        GameLocks locks,
        BaseObserver observer,
        ILogger<PlayService> logger) : IPlayService
    {
        /// <inheritdoc />
        public async Task<PlayStateResponse> NewGameAsync(
            Guid userId, string playerName, DifficultyEnum difficulty, int targetScore)
        {
            var person = await repository.GetPlayerByUserIdAsync(userId)
                ?? new Player { Id = Guid.NewGuid(), PlayerType = PlayerTypeEnum.RealPlayer, UserId = userId };
            person.PlayerName = playerName;
            await repository.CreateOrUpdatePlayerAsync(person);

            var botName = $"AI {difficulty}";
            var bot = await repository.GetPlayerByNameAsync(botName, PlayerTypeEnum.AIAgent)
                ?? await repository.CreateOrUpdatePlayerAsync(new Player
                {
                    Id = Guid.NewGuid(),
                    PlayerName = botName,
                    PlayerType = PlayerTypeEnum.AIAgent
                });

            var game = new ZonkStateMachine(observer);
            await game.InitStartGame(targetScore,
            [
                new InputPlayerModel(
                    person.PlayerName, new HumanInputHandler(), PlayerTypeEnum.RealPlayer, person.Id),
                new InputPlayerModel(
                    bot.PlayerName, new GrpcAgentInputHandler(channel.GetChannel(), difficulty),
                    PlayerTypeEnum.AIAgent, bot.Id, difficulty)
            ]);
            await store.SaveGameStateAsync(RedisGameStateStore.Map(game));

            return await locks.RunAsync(game.GameId, () => RunAsync(
                game, person.Id, GameRunner.GetOpeningEvents(game.GameContext)));
        }

        /// <inheritdoc />
        public async Task<PlayStateResponse> GetStateAsync(Guid gameId, Guid userId)
        {
            var (game, person) = await LoadAsync(gameId, userId);

            return CreateResponse(game, person.PlayerId, []);
        }

        /// <inheritdoc />
        public Task<PlayStateResponse> ResumeAsync(Guid gameId, Guid userId) =>
            locks.RunAsync(gameId, async () =>
            {
                var (game, person) = await LoadAsync(gameId, userId);

                return await RunAsync(game, person.PlayerId);
            });

        /// <inheritdoc />
        public Task<PlayStateResponse> SelectDiceAsync(Guid gameId, Guid userId, List<int> dice) =>
            locks.RunAsync(gameId, async () =>
            {
                var (game, person) = await LoadAsync(gameId, userId);
                CheckExpectedAction(game, person.PlayerId, ExpectedActionEnum.SelectDice);

                var roll = game.GameContext.CurrentRoll;
                if (!dice.IsTakenFromRoll(roll))
                    throw new RequestErrorException(HttpStatusCode.BadRequest,
                        $"There are no such dice in the roll {string.Join(", ", roll)}");
                if (!dice.HasValidCombos())
                    throw new RequestErrorException(HttpStatusCode.BadRequest,
                        "Every selected die must be a part of a scoring combination");

                GetInput(person).SetSelectedDice(dice);

                return await RunAsync(game, person.PlayerId);
            });

        /// <inheritdoc />
        public Task<PlayStateResponse> DecideAsync(Guid gameId, Guid userId, bool shouldContinue) =>
            locks.RunAsync(gameId, async () =>
            {
                var (game, person) = await LoadAsync(gameId, userId);
                CheckExpectedAction(game, person.PlayerId, ExpectedActionEnum.Decide);

                GetInput(person).SetShouldContinue(shouldContinue);

                return await RunAsync(game, person.PlayerId);
            });

        /// <summary>
        /// Plays until the next decision of the person and tells everyone who watches the game
        /// </summary>
        private async Task<PlayStateResponse> RunAsync(
            ZonkStateMachine game, Guid personId, List<GameEvent>? events = null)
        {
            events ??= [];
            var isOpponentUnavailable = false;
            try
            {
                await GameRunner.RunAsync(game, () => gameService.MakeStep(game.GameId, game), events);
            }
            catch (RpcException ex)
            {
                // Every finished step is saved, the move goes on from the same place after Resume
                logger.LogError(ex, "The AI service did not answer in the game {GameId}", game.GameId);
                isOpponentUnavailable = true;
            }

            var response = CreateResponse(game, personId, events, isOpponentUnavailable);
            if (events.Count > 0 || isOpponentUnavailable)
                await hub.Clients.Group(ZonkGameHub.GetGroupName(game.GameId)).GameUpdated(response);

            return response;
        }

        /// <summary>
        /// Loads the game of the user, someone else's game looks like a missing one
        /// </summary>
        private async Task<(ZonkStateMachine Game, PlayerState Person)> LoadAsync(Guid gameId, Guid userId)
        {
            var game = await store.LoadGameStateAsync(gameId);
            var player = await repository.GetPlayerByUserIdAsync(userId);
            var person = game?.GameContext.Players.FirstOrDefault(p => p.PlayerId == player?.Id);

            return game != null && person != null
                ? (game, person)
                : throw new EntityNotFoundException("Game", new() { { "GameId", gameId.ToString() } });
        }

        private static HumanInputHandler GetInput(PlayerState person) =>
            (HumanInputHandler)person.PlayerInputHandler;

        private static void CheckExpectedAction(
            ZonkStateMachine game, Guid personId, ExpectedActionEnum action)
        {
            var expected = GetExpectedAction(game, personId);
            if (expected != action)
                throw new RequestErrorException(HttpStatusCode.Conflict, game.IsGameOver
                    ? "The game is already over"
                    : $"The game expects another action: {expected}");
        }

        private static ExpectedActionEnum GetExpectedAction(ZonkStateMachine game, Guid personId)
        {
            if (game.IsGameOver || game.GameContext.CurrentPlayer.PlayerId != personId)
                return ExpectedActionEnum.None;

            return game.CurrentStateType.Name switch
            {
                nameof(SelectDiceState) => ExpectedActionEnum.SelectDice,
                nameof(AskContinueState) => ExpectedActionEnum.Decide,
                _ => ExpectedActionEnum.None
            };
        }

        private static PlayStateResponse CreateResponse(
            ZonkStateMachine game, Guid personId, List<GameEvent> events, bool isOpponentUnavailable = false)
        {
            var context = game.GameContext;
            var expected = GetExpectedAction(game, personId);

            return new PlayStateResponse
            {
                GameId = game.GameId,
                TargetScore = context.TargetScore,
                ExpectedAction = expected,
                You = CreateSide(context.Players.First(p => p.PlayerId == personId)),
                Opponent = CreateSide(context.Players.First(p => p.PlayerId != personId)),
                CurrentRoll = [.. context.CurrentRoll],
                AvailableCombinations = expected == ExpectedActionEnum.SelectDice
                    ? context.CurrentRoll.GetValidCombinations()
                    : [],
                IsGameOver = game.IsGameOver,
                WinnerId = context.Players.FirstOrDefault(p => p.IsWinner)?.PlayerId,
                IsOpponentUnavailable = isOpponentUnavailable,
                Events = events
            };
        }

        private static PlaySideResponse CreateSide(PlayerState player) =>
            new(player.PlayerId, player.PlayerName, player.TotalScore, player.TurnScore, player.RemainingDice);
    }
}

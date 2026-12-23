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
            var person = await SavePersonAsync(userId, playerName);

            var botName = $"AI {difficulty}";
            var bot = await repository.GetPlayerByNameAsync(botName, PlayerTypeEnum.AIAgent)
                ?? await repository.CreateOrUpdatePlayerAsync(new Player
                {
                    Id = Guid.NewGuid(),
                    PlayerName = botName,
                    PlayerType = PlayerTypeEnum.AIAgent
                });

            return await StartAsync(targetScore, CreateInput(person), new InputPlayerModel(
                bot.PlayerName, new GrpcAgentInputHandler(channel.GetChannel(), difficulty),
                PlayerTypeEnum.AIAgent, bot.Id, difficulty));
        }

        /// <inheritdoc />
        public async Task<PlayStateResponse> NewGameWithPersonAsync(
            Guid userId, string playerName, Guid opponentUserId, string opponentName, int targetScore)
        {
            var person = await SavePersonAsync(userId, playerName);
            var opponent = await SavePersonAsync(opponentUserId, opponentName);

            return await StartAsync(targetScore, CreateInput(person), CreateInput(opponent));
        }

        /// <inheritdoc />
        public Task<PlayStateResponse> GetStateAsync(Guid gameId, Guid userId, int? after = null) =>
            // The lock keeps the state and the events from the same moment
            locks.RunAsync(gameId, async () =>
            {
                var (game, person) = await LoadAsync(gameId, userId);
                var eventCount = await store.AppendEventsAsync(gameId, []);
                List<GameEvent> events = after < eventCount
                    ? await store.GetEventsAsync(gameId, after.Value)
                    : [];

                return await CreateResponseAsync(game, person.PlayerId, events, eventCount);
            });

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

        /// <inheritdoc />
        public Task<PlayStateResponse> SurrenderAsync(Guid gameId, Guid userId) =>
            locks.RunAsync(gameId, async () =>
            {
                var (game, person) = await LoadAsync(gameId, userId);
                if (game.IsGameOver)
                    throw new RequestErrorException(HttpStatusCode.Conflict, "The game is already over");

                var events = await GameRunner.SurrenderAsync(game, person.PlayerId);
                await store.SaveGameStateAsync(RedisGameStateStore.Map(game));

                return await PublishAsync(game, person.PlayerId, events);
            });

        private async Task<Player> SavePersonAsync(Guid userId, string name)
        {
            var person = await repository.GetPlayerByUserIdAsync(userId)
                ?? new Player { Id = Guid.NewGuid(), PlayerType = PlayerTypeEnum.RealPlayer, UserId = userId };
            person.PlayerName = name;

            return await repository.CreateOrUpdatePlayerAsync(person);
        }

        private static InputPlayerModel CreateInput(Player person) =>
            new(person.PlayerName, new HumanInputHandler(), PlayerTypeEnum.RealPlayer, person.Id);

        /// <param name="targetScore">The score to win</param>
        /// <param name="person">The person who gets the answer</param>
        /// <param name="opponent">The AI or another person</param>
        private async Task<PlayStateResponse> StartAsync(
            int targetScore, InputPlayerModel person, InputPlayerModel opponent)
        {
            var game = new ZonkStateMachine(observer);
            await game.InitStartGame(targetScore, [person, opponent]);
            await store.SaveGameStateAsync(RedisGameStateStore.Map(game));

            // Both are here at the start, though the opponent has not asked for the game yet
            foreach (var player in game.GameContext.Players)
                await store.SetOnlineAsync(game.GameId, player.PlayerId);

            return await locks.RunAsync(game.GameId, () => RunAsync(
                game, person.PlayerId, GameRunner.GetOpeningEvents(game.GameContext)));
        }

        /// <summary>
        /// Plays until the next decision of a person and tells everyone who watches the game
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

            return await PublishAsync(game, personId, events, isOpponentUnavailable);
        }

        /// <summary>
        /// Saves the events and tells every person in the game about them, each from the own side
        /// </summary>
        /// <returns>The game as the given person sees it</returns>
        private async Task<PlayStateResponse> PublishAsync(
            ZonkStateMachine game, Guid personId, List<GameEvent> events, bool isOpponentUnavailable = false)
        {
            var eventCount = await store.AppendEventsAsync(game.GameId, events);
            Task<PlayStateResponse> Create(Guid playerId) =>
                CreateResponseAsync(game, playerId, events, eventCount, isOpponentUnavailable);

            if (events.Count > 0 || isOpponentUnavailable)
            {
                var people = game.GameContext.Players.Where(p => p.PlayerType == PlayerTypeEnum.RealPlayer);
                foreach (var player in people)
                    await hub.Clients.Group(ZonkGameHub.GetGroupName(game.GameId, player.PlayerId))
                        .GameUpdated(await Create(player.PlayerId));
            }

            return await Create(personId);
        }

        /// <summary>
        /// Loads the game of the user, someone else's game looks like a missing one
        /// </summary>
        private async Task<(ZonkStateMachine Game, PlayerState Person)> LoadAsync(Guid gameId, Guid userId)
        {
            var game = await store.LoadGameStateAsync(gameId);
            var player = await repository.GetPlayerByUserIdAsync(userId);
            var person = game?.GameContext.Players.FirstOrDefault(p => p.PlayerId == player?.Id);

            if (game == null || person == null)
                throw new EntityNotFoundException("Game", new() { { "GameId", gameId.ToString() } });

            await store.SetOnlineAsync(gameId, person.PlayerId);

            return (game, person);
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

        private async Task<PlayStateResponse> CreateResponseAsync(
            ZonkStateMachine game, Guid personId, List<GameEvent> events, int eventCount,
            bool isOpponentUnavailable = false)
        {
            var context = game.GameContext;
            var opponent = context.Players.First(p => p.PlayerId != personId);
            var isOpponentPerson = opponent.PlayerType == PlayerTypeEnum.RealPlayer;
            var expected = GetExpectedAction(game, personId);

            return new PlayStateResponse
            {
                GameId = game.GameId,
                TargetScore = context.TargetScore,
                ExpectedAction = expected,
                You = CreateSide(context.Players.First(p => p.PlayerId == personId)),
                Opponent = CreateSide(opponent),
                CurrentRoll = [.. context.CurrentRoll],
                AvailableCombinations = expected == ExpectedActionEnum.SelectDice
                    ? context.CurrentRoll.GetValidCombinations()
                    : [],
                IsGameOver = game.IsGameOver,
                WinnerId = context.Players.FirstOrDefault(p => p.IsWinner)?.PlayerId,
                IsOpponentUnavailable = isOpponentUnavailable,
                IsOpponentPerson = isOpponentPerson,
                IsOpponentOnline = !isOpponentPerson
                    || await store.IsOnlineAsync(game.GameId, opponent.PlayerId),
                Events = events,
                EventCount = eventCount
            };
        }

        private static PlaySideResponse CreateSide(PlayerState player) =>
            new(player.PlayerId, player.PlayerName, player.TotalScore, player.TurnScore, player.RemainingDice);
    }
}

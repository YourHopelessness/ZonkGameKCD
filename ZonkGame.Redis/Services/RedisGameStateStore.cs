using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using System.Text.Json;
using ZonkGame.DB.Enum;
using ZonkGame.DB.Exceptions;
using ZonkGame.DB.Repositories.Interfaces;
using ZonkGameAI.RPC;
using ZonkGameAI.RPC.AIClient;
using ZonkGameCore.FSM;
using ZonkGameCore.FSM.States;
using ZonkGameCore.InputHandler;
using ZonkGameCore.Model;
using ZonkGameCore.Observer;
using ZonkGameRedis.Utils;

namespace ZonkGameRedis.Services
{
    public interface IGameStateStore
    {
        /// <summary>
        /// Save the state of the game
        /// </summary>
        /// <param name="gameState">The state of the game</param>
        Task SaveGameStateAsync(StoredFSMModel gameState);
        /// <summary>
        /// Download the state of the game
        /// </summary>
        /// <param name="gameId">Identifier of the game</param>
        Task<ZonkStateMachine?> LoadGameStateAsync(Guid gameId);
        /// <summary>
        /// Delete the state of the game
        /// </summary>
        /// <param name="gameId">Identifier of the game</param>
        Task DeleteGameStateAsync(Guid gameId);

        /// <summary>
        /// Get games that are in the cache from the selected
        /// </summary>
        /// <param name="gamesid"></param>
        /// <returns></returns>
        Task<List<Guid>> GetStoredGames(List<Guid> gamesid);

        /// <summary>
        /// Add events to the end of the history of the game
        /// </summary>
        /// <returns>How many events the game has now</returns>
        Task<int> AppendEventsAsync(Guid gameId, List<GameEvent> events);

        /// <summary>
        /// Get the history of the game without the first events
        /// </summary>
        /// <param name="gameId">Identifier of the game</param>
        /// <param name="after">How many events to skip</param>
        Task<List<GameEvent>> GetEventsAsync(Guid gameId, int after);

        /// <summary>
        /// Remember that the player looks at the game now
        /// </summary>
        Task SetOnlineAsync(Guid gameId, Guid playerId);

        /// <summary>
        /// Whether the player has looked at the game recently
        /// </summary>
        Task<bool> IsOnlineAsync(Guid gameId, Guid playerId);
    }

    public class RedisGameStateStore(
        IGrpcChannelSingletone channel,
        BaseObserver baseObserver,
        IRedisConnectionProvider redisConnection,
        ILoggerFactory factory,
        IGameRepository repository) : IGameStateStore
    {
        /// <summary>Longer than the client is silent while it shows a move of the opponent</summary>
        private static readonly TimeSpan _onlineTime = TimeSpan.FromSeconds(30);

        private readonly ILogger<RedisGameStateStore> _logger = factory.CreateLogger<RedisGameStateStore>();

        /// <summary>
        /// Returns game identifiers that exist in the cache.
        /// </summary>
        /// <param name="gamesid">List of game IDs to check</param>
        /// <returns>IDs found in cache</returns>
        public async Task<List<Guid>> GetStoredGames(List<Guid> gamesid)
        {
            var redisKeys = gamesid.Select(g => (RedisKey)GetKey(g)).ToArray();
            RedisValue[] results =
                await redisConnection.GetDatabase().StringGetAsync(redisKeys);

            var storedGameIds = new List<Guid>();

            for (int i = 0; i < gamesid.Count; i++)
            {
                if (results[i].HasValue)
                {
                    storedGameIds.Add(gamesid[i]);
                }
            }

            return storedGameIds;
        }

        /// <inheritdoc />
        public async Task SaveGameStateAsync(StoredFSMModel gameState)
        {
            var json = StoredFSMSerializer.Serialize(gameState);
            var key = GetKey(gameState.GameId);

            TimeSpan expiry = gameState.StateName == nameof(GameOverState)
                ? TimeSpan.FromMinutes(5)
                : TimeSpan.FromDays(1);

            await redisConnection.GetDatabase().StringSetAsync(key, json, expiry);
        }

        /// <inheritdoc />
        public async Task<ZonkStateMachine?> LoadGameStateAsync(Guid gameId)
        {
            var json = await redisConnection.GetDatabase().StringGetAsync(GetKey(gameId));
            var game = await repository.GetGameByIdAsync(gameId);

            var desirialized = json.HasValue && game != null ? StoredFSMSerializer.Deserialize(json!)
                : throw new EntityNotFoundException("Game", new() { { "GameId", gameId.ToString() } });

            desirialized.IsGameOver = game.EndedAt != null || game.Winner != null;

            desirialized.Players.ForEach(p =>
            {
                p.PlayerInputHandler = p.PlayerType == PlayerTypeEnum.RealPlayer
                        ? new HumanInputHandler()
                        : p.PlayerType == PlayerTypeEnum.AIAgent
                        ? new GrpcAgentInputHandler(channel.GetChannel(), p.Difficulty)
                        : new RestInputHandler();
            });

            return new ZonkStateMachine(baseObserver, desirialized);
        }

        /// <inheritdoc />
        public async Task DeleteGameStateAsync(Guid gameId)
        {
            await redisConnection.GetDatabase().KeyDeleteAsync(GetKey(gameId));
            await redisConnection.GetDatabase().KeyDeleteAsync(GetEventsKey(gameId));
        }

        /// <inheritdoc />
        public async Task<int> AppendEventsAsync(Guid gameId, List<GameEvent> events)
        {
            var database = redisConnection.GetDatabase();
            var key = GetEventsKey(gameId);
            if (events.Count == 0)
                return (int)await database.ListLengthAsync(key);

            RedisValue[] values = [.. events.Select(x => (RedisValue)JsonSerializer.Serialize(x))];
            var count = await database.ListRightPushAsync(key, values);
            await database.KeyExpireAsync(key, TimeSpan.FromDays(1));

            return (int)count;
        }

        /// <inheritdoc />
        public async Task<List<GameEvent>> GetEventsAsync(Guid gameId, int after)
        {
            var values = await redisConnection.GetDatabase().ListRangeAsync(GetEventsKey(gameId), after);

            return [.. values.Select(x => JsonSerializer.Deserialize<GameEvent>(x.ToString())!)];
        }

        /// <inheritdoc />
        public async Task SetOnlineAsync(Guid gameId, Guid playerId)
        {
            await redisConnection.GetDatabase()
                .StringSetAsync(GetOnlineKey(gameId, playerId), "1", _onlineTime);
        }

        /// <inheritdoc />
        public async Task<bool> IsOnlineAsync(Guid gameId, Guid playerId)
        {
            return await redisConnection.GetDatabase().KeyExistsAsync(GetOnlineKey(gameId, playerId));
        }

        /// <summary>
        /// Converts a state machine to a storable model.
        /// </summary>
        /// <param name="zfsm">State machine instance</param>
        /// <returns>Serialized model</returns>
        public static StoredFSMModel Map(ZonkStateMachine zfsm)
        {
            return new StoredFSMModel
            {
                CurrentPlayerId = zfsm.GameContext.CurrentPlayer.PlayerId,
                CurrentRoll = [.. zfsm.GameContext.CurrentRoll],
                GameId = zfsm.GameId,
                GameMode = zfsm.GameContext.Players.All(x => x.PlayerType == PlayerTypeEnum.RealPlayer) ? ModesEnum.PvP
                    : zfsm.GameContext.Players.All(x => x.PlayerType == PlayerTypeEnum.AIAgent) ? ModesEnum.EvE :
                    ModesEnum.PvE,
                IsGameOver = zfsm.IsGameOver,
                IsGameStarted = zfsm.IsGameStarted,
                Players = [.. zfsm.GameContext.Players.Select(p => new StoredPlayerModel
            {
                PlayerId = p.PlayerId,
                PlayerName = p.PlayerName,
                TotalScore = p.TotalScore,
                TurnScore = p.TurnScore,
                IsWinner = p.IsWinner,
                RemainingDice = p.RemainingDice,
                PlayerType = p.PlayerType,
                Difficulty = p.Difficulty,
                IsCurrentPlayer = zfsm.GameContext.CurrentPlayer.PlayerId == p.PlayerId,
                TurnsCount = p.TurnsCount,
            })],
                RoundCount = zfsm.RoundCount,
                StateName = zfsm.GetStateName(),
                TargetScore = zfsm.GameContext.TargetScore
            };
        }

        private static string GetKey(Guid gameId) => $"game:{gameId}";

        private static string GetEventsKey(Guid gameId) => $"game:{gameId}:events";

        private static string GetOnlineKey(Guid gameId, Guid playerId) => $"game:{gameId}:online:{playerId}";
    }
}

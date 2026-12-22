using ZonkGame.DB.Entites.Zonk;
using ZonkGame.DB.Enum;
using ZonkGame.DB.GameRepository.Interfaces;
using ZonkGame.DB.Repositories.Interfaces;
using ZonkGameCore.FSM;
using ZonkGameCore.FSM.States;
using ZonkGameCore.InputHandler;
using ZonkGameCore.InputParams;
using ZonkGameCore.Model;
using ZonkGameCore.Observer;

namespace ZonkGame.FSM.Tests;

public class GameRunnerTests
{
    private const int TargetScore = 2000;
    private readonly HumanInputHandler _input = new();

    /// <summary>The person is asked, the bot plays by itself, the game reaches the end</summary>
    [Fact]
    public async Task PlaysUntilThePersonHasToDecide()
    {
        var game = await CreateGame(new GreedyBot());
        List<GameEvent> events = [];

        for (int actions = 0; !game.IsGameOver && actions < 10000; actions++)
        {
            await GameRunner.RunAsync(game, game.Handle, events);
            if (game.IsGameOver)
                break;

            // The bot never leaves its turn unfinished
            Assert.Equal("person", game.GameContext.CurrentPlayer.PlayerName);
            if (game.CurrentStateType == typeof(SelectDiceState))
            {
                _input.SetSelectedDice(game.GameContext.CurrentRoll.GetValidCombinations()[0]);
            }
            else
            {
                Assert.Equal(typeof(AskContinueState), game.CurrentStateType);
                _input.SetShouldContinue(false);
            }
        }

        var winner = Assert.Single(game.GameContext.Players, p => p.IsWinner);
        var last = events[^1];
        Assert.Equal(GameEventType.GameOver, last.Type);
        Assert.Equal(winner.PlayerId, last.PlayerId);
        Assert.InRange(winner.TotalScore, TargetScore, int.MaxValue);
        Assert.Equal(0, winner.TurnScore);

        // The other player did not get a useless turn after the winner
        Assert.Equal(winner.PlayerId, events[^2].PlayerId);
        Assert.Contains(events, e => e.Type == GameEventType.DiceSelected && e.PlayerName == "bot");
        Assert.All(events, e => Assert.Equal(
            e.Type is GameEventType.DiceRolled or GameEventType.DiceSelected, e.Dice.Length > 0));
    }

    /// <summary>Without a decision nothing changes, however many times the game is resumed</summary>
    [Fact]
    public async Task WaitsWithoutChanges()
    {
        var game = await CreateGame(new GreedyBot());
        await GameRunner.RunAsync(game, game.Handle, []);
        var state = game.CurrentStateType;
        List<GameEvent> events = [];

        await GameRunner.RunAsync(game, game.Handle, events);

        Assert.Empty(events);
        Assert.Equal(state, game.CurrentStateType);
    }

    /// <summary>A broken bot must stop the game, not hang it</summary>
    [Fact]
    public async Task StopsWhenTheBotBreaksTheRules()
    {
        var game = await CreateGame(new BrokenBot());

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            for (int i = 0; i < 10000; i++)
            {
                await GameRunner.RunAsync(game, game.Handle, []);
                if (game.CurrentStateType == typeof(SelectDiceState))
                    _input.SetSelectedDice(game.GameContext.CurrentRoll.GetValidCombinations()[^1]);
                else
                    _input.SetShouldContinue(false);
            }
        });
    }

    private async Task<ZonkStateMachine> CreateGame(IInputAsyncHandler bot)
    {
        var game = new ZonkStateMachine(new SilentObserver());
        await game.InitStartGame(TargetScore,
        [
            new InputPlayerModel("person", _input, PlayerTypeEnum.RealPlayer, null),
            new InputPlayerModel("bot", bot, PlayerTypeEnum.AIAgent, null)
        ]);

        return game;
    }

    private class GreedyBot : IInputAsyncHandler
    {
        public Task<IEnumerable<int>?> HandleSelectDiceInputAsync(
            IEnumerable<int> roll, TurnInfo turn, Guid gameid, Guid playerId) =>
            Task.FromResult<IEnumerable<int>?>(roll.GetValidCombinations()[0]);

        public Task<bool?> HandleShouldContinueGameInputAsync(TurnInfo turn, Guid gameid, Guid playerId) =>
            Task.FromResult<bool?>(turn.TurnScore < 300);
    }

    private class BrokenBot : IInputAsyncHandler
    {
        public Task<IEnumerable<int>?> HandleSelectDiceInputAsync(
            IEnumerable<int> roll, TurnInfo turn, Guid gameid, Guid playerId) =>
            Task.FromResult<IEnumerable<int>?>([]);

        public Task<bool?> HandleShouldContinueGameInputAsync(TurnInfo turn, Guid gameid, Guid playerId) =>
            Task.FromResult<bool?>(false);
    }

    private class SilentObserver() : BaseObserver(new EmptyAudit(), new EmptyRepository())
    {
        public override void Error(Exception e) { }
        protected override void Info(string message) { }
    }

    private class EmptyAudit : IAuditWriter
    {
        public Task WriteFailedTurnAuditAsync(Guid gameId, Guid currentPlayerId, int turnScore, int totalScore,
            int opponentScore, IEnumerable<int> currentRoll) => Task.CompletedTask;
        public Task WriteSelectedDiceAuditAsync(Guid gameId, Guid currentPlayerId, int turnScore, int totalScore,
            int opponentScore, IEnumerable<int> selectDice, IEnumerable<int[]> avaliableCombination,
            IEnumerable<int> currentRoll) => Task.CompletedTask;
        public Task WriteContinueTurnAuditAsync(Guid gameId, Guid currentPlayerId, int turnScore, int totalScore,
            int opponentScore, int remainingDice) => Task.CompletedTask;
        public Task WriteFinishTurnAuditAsync(Guid gameId, Guid currentPlayerId, int turnScore, int totalScore,
            int opponentScore, int remainingDice) => Task.CompletedTask;
    }

    private class EmptyRepository : IGameRepository
    {
        public Task CreateNewGameAsync(Guid gameId, int targetScore, List<Guid> players, ModesEnum gameType,
            string initState) => Task.CompletedTask;
        public Task UpdateGameStateAsync(Guid gameId, string newState) => Task.CompletedTask;
        public Task SetGameWinner(Guid gameId, Guid playerId) => Task.CompletedTask;
        public Task<Game?> GetGameByIdAsync(Guid gameId) => throw new NotSupportedException();
        public Task<GamePlayer> GetGamePlayerAsync(Guid gameId, Guid playerId) => throw new NotSupportedException();
        public Task<Player?> GetPlayerAsync(Guid playerId) => throw new NotSupportedException();
        public Task<Player?> GetPlayerByNameAsync(string playerName, PlayerTypeEnum playerType) =>
            throw new NotSupportedException();
        public Task<Player?> GetPlayerByUserIdAsync(Guid userId) => throw new NotSupportedException();
        public Task<Player> CreateOrUpdatePlayerAsync(Player player) => throw new NotSupportedException();
        public Task DeleteGamesAsync(List<Game> games) => throw new NotSupportedException();
        public Task<List<Game>> GetAllNotFinishedGames() => throw new NotSupportedException();
        public Task FinishGameAsync(Guid gameId) => throw new NotSupportedException();
    }
}

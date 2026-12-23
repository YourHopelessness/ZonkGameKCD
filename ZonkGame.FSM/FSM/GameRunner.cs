using ZonkGameCore.Context;
using ZonkGameCore.FSM.States;
using ZonkGameCore.Model;

namespace ZonkGameCore.FSM
{
    /// <summary>
    /// Plays the game forward until a person has to decide something or the game is over
    /// </summary>
    public static class GameRunner
    {
        /// <summary>
        /// How the first player of a new game was chosen
        /// </summary>
        public static List<GameEvent> GetOpeningEvents(GameContext context) =>
        [
            .. context.OpeningThrows.Select(x => CreateEvent(GameEventType.OpeningRolled, x.Player, x.Dice)),
            CreateEvent(GameEventType.FirstPlayerChosen, context.Players[0])
        ];

        /// <summary>
        /// Makes steps one by one and collects what happened
        /// </summary>
        /// <param name="fsm">The game</param>
        /// <param name="makeStep">Makes one step and saves the game</param>
        /// <param name="events">Filled step by step, so the events survive an exception in a later step</param>
        public static async Task RunAsync(
            ZonkStateMachine fsm,
            Func<Task<StateResponseModel>> makeStep,
            List<GameEvent> events)
        {
            while (!fsm.IsGameOver)
            {
                // The step can pass the turn, so remember who made it
                var player = fsm.GameContext.CurrentPlayer;
                var handledState = fsm.CurrentStateType;

                var step = await makeStep();
                if (step.NeedDiceSelection || step.NeedContinueDecision)
                    return;

                if (!step.TransitToNewState)
                    throw new InvalidOperationException(
                        $"The player {player.PlayerName} selected dice that do not match the rules");

                AddEvents(fsm, handledState, player, events);
            }
        }

        /// <summary>
        /// Ends the game because the player gives up
        /// </summary>
        public static async Task<List<GameEvent>> SurrenderAsync(ZonkStateMachine fsm, Guid playerId)
        {
            var loser = fsm.GameContext.Players.First(p => p.PlayerId == playerId);
            var winner = await fsm.SurrenderAsync(playerId);

            return
            [
                CreateEvent(GameEventType.Surrendered, loser),
                CreateEvent(GameEventType.GameOver, winner)
            ];
        }

        private static void AddEvents(
            ZonkStateMachine fsm, Type handledState, PlayerState player, List<GameEvent> events)
        {
            void Add(GameEventType type, IEnumerable<int>? dice = null) =>
                events.Add(CreateEvent(type, player, dice));

            switch (handledState.Name)
            {
                case nameof(StartTurnState):
                    Add(GameEventType.TurnStarted);
                    break;
                case nameof(RollDiceState):
                    Add(GameEventType.DiceRolled, fsm.GameContext.CurrentRoll);
                    if (fsm.CurrentStateType == typeof(EndTurnState))
                        Add(GameEventType.TurnFailed);
                    break;
                case nameof(SelectDiceState):
                    Add(GameEventType.DiceSelected, fsm.GameContext.LastSelectedDice);
                    break;
                case nameof(AskContinueState):
                    Add(fsm.CurrentStateType == typeof(RollDiceState)
                        ? GameEventType.TurnContinued
                        : GameEventType.TurnStopped);
                    break;
                case nameof(EndTurnState):
                    Add(GameEventType.TurnEnded);
                    break;
                case nameof(GameOverState):
                    player = fsm.GameContext.Players.First(p => p.IsWinner);
                    Add(GameEventType.GameOver);
                    break;
            }
        }

        private static GameEvent CreateEvent(
            GameEventType type, PlayerState player, IEnumerable<int>? dice = null) => new(
                type,
                player.PlayerId,
                player.PlayerName,
                [.. dice ?? []],
                player.TurnScore,
                player.TotalScore,
                player.RemainingDice);
    }
}

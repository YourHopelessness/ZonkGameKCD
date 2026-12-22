using ZonkGameCore.Model;
using ZonkGameCore.Observer;

namespace ZonkGameCore.FSM.States
{
    /// <summary>
    /// Status of the end of the course
    /// </summary>
    public class EndTurnState(BaseObserver observer, ZonkStateMachine fsm) : BaseGameState(observer, fsm)
    {
        public override async Task<StateResponseModel> HandleAsync()
        {
            // Plus points for the course in the general account of the player
            _fsm.GameContext.CurrentPlayer.AddingTotalScore();

            await _observer.EndTurn();

            // The points are already in the general account
            _fsm.GameContext.CurrentPlayer.TurnScore = 0;

            // The first player to reach the target wins at once: the opponent could not change the result anyway
            if (_fsm.GameContext.CurrentPlayer.TotalScore >= _fsm.GameContext.TargetScore)
            {
                _fsm.TransitionTo<GameOverState>();

                return new StateResponseModel();
            }

            if (_fsm.GameContext.CurrentPlayer.TurnsCount == _fsm.GameContext.GetOpponentPlayer().TurnsCount)
            {
                _fsm.RoundCount++;
            }

            // The game is not over, the move is transmitted to the next player
            _fsm.GameContext.NextPlayer();
            _fsm.TransitionTo<StartTurnState>();

            return new StateResponseModel();
        }
    }
}

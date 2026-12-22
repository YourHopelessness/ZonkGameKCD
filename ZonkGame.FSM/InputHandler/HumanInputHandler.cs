using ZonkGameCore.InputParams;
using ZonkGameCore.Model;

namespace ZonkGameCore.InputHandler
{
    /// <summary>
    /// Input of a person. Never waits: without a decision the game stops and asks for it.
    /// Lives as long as the loaded game, each decision is used once
    /// </summary>
    public class HumanInputHandler : IInputAsyncHandler
    {
        private IReadOnlyList<int>? _selectedDice;
        private bool? _shouldContinue;

        /// <summary>Set the dice that the person sets aside</summary>
        public void SetSelectedDice(IEnumerable<int> dice) => _selectedDice = [.. dice];

        /// <summary>Set whether the person throws again</summary>
        public void SetShouldContinue(bool shouldContinue) => _shouldContinue = shouldContinue;

        /// <inheritdoc />
        public Task<IEnumerable<int>?> HandleSelectDiceInputAsync(
            IEnumerable<int> roll, TurnInfo turn, Guid gameid, Guid playerId)
        {
            IEnumerable<int>? dice = _selectedDice;
            _selectedDice = null;

            return Task.FromResult(dice);
        }

        /// <inheritdoc />
        public Task<bool?> HandleShouldContinueGameInputAsync(TurnInfo turn, Guid gameid, Guid playerId)
        {
            var decision = _shouldContinue;
            _shouldContinue = null;

            return Task.FromResult(decision);
        }
    }
}

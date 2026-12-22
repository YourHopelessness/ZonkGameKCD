namespace ZonkGameCore.Model
{
    /// <summary>
    /// What the player knows about the game when making a decision
    /// </summary>
    /// <param name="PlayerScore">Total score of the player, without the current turn</param>
    /// <param name="OpponentScore">Total score of the opponent</param>
    /// <param name="TurnScore">Points of the current turn that can still be lost</param>
    /// <param name="RemainingDice">Dice in the current roll when selecting, dice for the next roll when continuing</param>
    /// <param name="TargetScore">Score needed to win</param>
    public record TurnInfo(int PlayerScore, int OpponentScore, int TurnScore, int RemainingDice, int TargetScore);
}

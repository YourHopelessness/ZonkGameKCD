using System.ComponentModel.DataAnnotations;
using ZonkGame.DB.Enum;

namespace ZonkGameApi.Request
{
    /// <summary>
    /// Start a game against the AI
    /// </summary>
    public class NewGameRequest
    {
        /// <summary>How well the AI plays: 0 easy, 1 medium, 2 hard</summary>
        [EnumDataType(typeof(DifficultyEnum))]
        public DifficultyEnum Difficulty { get; set; } = DifficultyEnum.Medium;

        /// <summary>The score to win</summary>
        [Range(500, 10000)]
        public int TargetScore { get; set; } = 3000;

        /// <summary>The name to show, by default the name of the user</summary>
        [MinLength(3), MaxLength(255)]
        public string? PlayerName { get; set; }
    }

    /// <summary>
    /// Set dice aside
    /// </summary>
    public class PlaySelectDiceRequest
    {
        /// <summary>Identifier of the game</summary>
        public Guid GameId { get; set; }

        /// <summary>Values of the dice, for example [1, 5]</summary>
        [Required, MinLength(1), MaxLength(6)]
        public required List<int> Dice { get; set; }
    }

    /// <summary>
    /// Throw again or take the points
    /// </summary>
    public class PlayDecideRequest
    {
        /// <summary>Identifier of the game</summary>
        public Guid GameId { get; set; }

        /// <summary>true to throw again, false to take the points and pass the turn</summary>
        [Required]
        public required bool ShouldContinue { get; set; }
    }
}

using Microsoft.AspNetCore.Mvc;
using System.Net;
using ZonkGameApi.Request;
using ZonkGameCore.Exceptions;
using ZonkGameSignalR.Play;

namespace ZonkGameApi.Controllers
{
    /// <summary>
    /// The game of a person against the AI. Every answer has the state and the events since the previous action
    /// </summary>
    [ApiController]
    [Route("[controller]")]
    public class PlayController(IPlayService playService) : ControllerBase
    {
        /// <summary>Start a new game, the AI makes its move at once if it goes first</summary>
        [HttpPost("NewGame")]
        public async Task<ActionResult<PlayStateResponse>> NewGame([FromBody] NewGameRequest request)
        {
            var name = request.PlayerName
                ?? User.FindFirst("name")?.Value
                ?? User.FindFirst("username")?.Value
                ?? "Player";

            return Ok(await playService.NewGameAsync(GetUserId(), name, request.Difficulty, request.TargetScore));
        }

        /// <summary>Get the game without changing it</summary>
        [HttpGet("GetState")]
        public async Task<ActionResult<PlayStateResponse>> GetState([FromQuery] Guid gameId) =>
            Ok(await playService.GetStateAsync(gameId, GetUserId()));

        /// <summary>Finish the interrupted move of the AI, needed only after isOpponentUnavailable</summary>
        [HttpPost("Resume")]
        public async Task<ActionResult<PlayStateResponse>> Resume([FromQuery] Guid gameId) =>
            Ok(await playService.ResumeAsync(gameId, GetUserId()));

        /// <summary>Set dice aside, when expectedAction is SelectDice</summary>
        [HttpPost("SelectDice")]
        public async Task<ActionResult<PlayStateResponse>> SelectDice([FromBody] PlaySelectDiceRequest request) =>
            Ok(await playService.SelectDiceAsync(request.GameId, GetUserId(), request.Dice));

        /// <summary>Throw again or take the points, when expectedAction is Decide</summary>
        [HttpPost("Decide")]
        public async Task<ActionResult<PlayStateResponse>> Decide([FromBody] PlayDecideRequest request) =>
            Ok(await playService.DecideAsync(request.GameId, GetUserId(), request.ShouldContinue));

        private Guid GetUserId() =>
            Guid.TryParse(User.FindFirst("sub")?.Value, out var userId)
                ? userId
                : throw new RequestErrorException(HttpStatusCode.Unauthorized, "The user is not defined");
    }
}

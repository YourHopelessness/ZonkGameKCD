using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Net;
using ZonkGameApi.Request;
using ZonkGameApi.Response;
using ZonkGameApi.Services;
using ZonkGameCore.Exceptions;
using ZonkGameSignalR.Play;

namespace ZonkGameApi.Controllers
{
    /// <summary>
    /// The game of a person against the AI or another person. Every answer has the state and the events since the previous action
    /// </summary>
    [ApiController]
    [Route("[controller]")]
    public class PlayController(IPlayService playService, IInviteService inviteService) : ControllerBase
    {
        /// <summary>Start a new game, the AI makes its move at once if it goes first</summary>
        [HttpPost("NewGame")]
        public async Task<ActionResult<PlayStateResponse>> NewGame([FromBody] NewGameRequest request)
        {
            var name = request.PlayerName ?? GetUserName() ?? DefaultName;

            return Ok(await playService.NewGameAsync(GetUserId(), name, request.Difficulty, request.TargetScore));
        }

        /// <summary>
        /// Invite another person to a new game. Send them the identifier and ask GetInvite until it has a game
        /// </summary>
        [HttpPost("CreateInvite")]
        public async Task<ActionResult<InviteResponse>> CreateInvite([FromBody] CreateInviteRequest request) =>
            Ok(await inviteService.CreateAsync(GetUserId(), GetPersonName(request.PlayerName), request.TargetScore));

        /// <summary>Get the invitation, for the one who sent it and for the one who received it</summary>
        [HttpGet("GetInvite")]
        public async Task<ActionResult<InviteResponse>> GetInvite([FromQuery] Guid inviteId) =>
            Ok(await inviteService.GetAsync(inviteId, GetUserId()));

        /// <summary>Accept the invitation, the game starts at once</summary>
        [HttpPost("AcceptInvite")]
        public async Task<ActionResult<PlayStateResponse>> AcceptInvite([FromBody] AcceptInviteRequest request) =>
            Ok(await inviteService.AcceptAsync(request.InviteId, GetUserId(), GetPersonName(request.PlayerName)));

        /// <summary>Take the invitation back, nothing changes if the game has already started</summary>
        [HttpPost("CancelInvite")]
        public async Task<ActionResult<InviteResponse>> CancelInvite([FromQuery] Guid inviteId) =>
            Ok(await inviteService.CancelAsync(inviteId, GetUserId()));

        /// <summary>
        /// Get the game without changing it. With after (eventCount of the last answer) it also returns
        /// the events that the user has not seen, this is how one person sees the moves of the other
        /// </summary>
        [HttpGet("GetState")]
        public async Task<ActionResult<PlayStateResponse>> GetState(
            [FromQuery] Guid gameId, [FromQuery, Range(0, int.MaxValue)] int? after = null) =>
            Ok(await playService.GetStateAsync(gameId, GetUserId(), after));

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

        /// <summary>Give up, the opponent wins</summary>
        [HttpPost("Surrender")]
        public async Task<ActionResult<PlayStateResponse>> Surrender([FromQuery] Guid gameId) =>
            Ok(await playService.SurrenderAsync(gameId, GetUserId()));

        private const string DefaultName = "Player";

        private string? GetUserName() =>
            User.FindFirst("name")?.Value ?? User.FindFirst("username")?.Value;

        /// <summary>Another person sees this name, so the name of the account is more important than the sent one</summary>
        private string GetPersonName(string? sentName) =>
            GetUserName() ?? (string.IsNullOrWhiteSpace(sentName) ? DefaultName : sentName);

        private Guid GetUserId() =>
            Guid.TryParse(User.FindFirst("sub")?.Value, out var userId)
                ? userId
                : throw new RequestErrorException(HttpStatusCode.Unauthorized, "The user is not defined");
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ZonkGame.DB.Exceptions;
using ZonkGameCore.Exceptions;
using ZonkGameSignalR.Play;

namespace ZonkGameApi.Hubs
{
    /// <summary>
    /// Messages that the client receives
    /// </summary>
    public interface IZonkGameClient
    {
        /// <summary>The game went forward: the events to show and the state after them</summary>
        Task GameUpdated(PlayStateResponse state);
    }

    /// <summary>
    /// The game of a person in real time.
    /// A browser passes the token in the access_token query parameter
    /// </summary>
    [Authorize]
    public class ZonkGameHub(IPlayService playService) : Hub<IZonkGameClient>
    {
        /// <summary>
        /// All connections of one player in the game. Each player has an own group,
        /// because the state is written from the side of the player
        /// </summary>
        public static string GetGroupName(Guid gameId, Guid playerId) => $"game:{gameId}:{playerId}";

        /// <summary>
        /// Join the game, also after a reconnect. Returns the current state only to the caller
        /// </summary>
        public async Task<PlayStateResponse> JoinGame(Guid gameId)
        {
            // Checks that the game belongs to the user, so it goes before the group
            var state = await Run(userId => playService.GetStateAsync(gameId, userId));
            await Groups.AddToGroupAsync(Context.ConnectionId, GetGroupName(gameId, state.You.PlayerId));

            return await Run(userId => playService.ResumeAsync(gameId, userId));
        }

        /// <summary>Set dice aside, the result comes in GameUpdated</summary>
        public Task SelectDice(Guid gameId, List<int> dice) =>
            Run(userId => playService.SelectDiceAsync(gameId, userId, dice));

        /// <summary>Throw again or take the points, the result comes in GameUpdated</summary>
        public Task Decide(Guid gameId, bool shouldContinue) =>
            Run(userId => playService.DecideAsync(gameId, userId, shouldContinue));

        /// <summary>
        /// Runs the action for the current user, the client sees only the text of a HubException
        /// </summary>
        private async Task<PlayStateResponse> Run(Func<Guid, Task<PlayStateResponse>> action)
        {
            if (!Guid.TryParse(Context.User?.FindFirst("sub")?.Value, out var userId))
                throw new HubException("The user is not defined");

            try
            {
                return await action(userId);
            }
            catch (RequestErrorException ex)
            {
                throw new HubException(ex.Errors.ToString());
            }
            catch (EntityNotFoundException ex)
            {
                throw new HubException(ex.Description);
            }
        }
    }
}

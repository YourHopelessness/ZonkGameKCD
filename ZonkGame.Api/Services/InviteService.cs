using System.Net;
using ZonkGame.DB.Exceptions;
using ZonkGameApi.Response;
using ZonkGameCore.Exceptions;
using ZonkGameRedis.Services;
using ZonkGameSignalR.Play;

namespace ZonkGameApi.Services
{
    /// <summary>
    /// Brings two people together: one creates an invitation, the other one accepts it and the game starts
    /// </summary>
    public interface IInviteService
    {
        /// <summary>Create an invitation to a new game</summary>
        Task<InviteResponse> CreateAsync(Guid userId, string playerName, int targetScore);

        /// <summary>Get the invitation</summary>
        Task<InviteResponse> GetAsync(Guid inviteId, Guid userId);

        /// <summary>Accept the invitation and start the game</summary>
        Task<PlayStateResponse> AcceptAsync(Guid inviteId, Guid userId, string playerName);

        /// <summary>Take the invitation back, if the game has not started yet</summary>
        Task<InviteResponse> CancelAsync(Guid inviteId, Guid userId);
    }

    /// <inheritdoc cref="IInviteService" />
    public class InviteService(IInviteStore store, IPlayService playService) : IInviteService
    {
        // Not the locks of the games: a game takes its own lock while the invitation is being accepted
        private static readonly GameLocks _locks = new();

        /// <inheritdoc />
        public async Task<InviteResponse> CreateAsync(Guid userId, string playerName, int targetScore)
        {
            var invite = new StoredInvite
            {
                Id = Guid.NewGuid(),
                HostUserId = userId,
                HostName = playerName,
                TargetScore = targetScore
            };
            await store.SaveAsync(invite);

            return CreateResponse(invite, userId);
        }

        /// <inheritdoc />
        public async Task<InviteResponse> GetAsync(Guid inviteId, Guid userId) =>
            CreateResponse(await LoadAsync(inviteId), userId);

        /// <inheritdoc />
        public Task<PlayStateResponse> AcceptAsync(Guid inviteId, Guid userId, string playerName) =>
            _locks.RunAsync(inviteId, async () =>
            {
                var invite = await LoadAsync(inviteId);
                if (invite.HostUserId == userId)
                    throw new RequestErrorException(HttpStatusCode.Conflict, "This is your own invitation");

                if (invite.GameId is { } gameId)
                {
                    // The answer to the first request could be lost
                    return invite.GuestUserId == userId
                        ? await playService.GetStateAsync(gameId, userId, 0)
                        : throw new RequestErrorException(
                            HttpStatusCode.Conflict, "Someone else has accepted the invitation");
                }

                var state = await playService.NewGameWithPersonAsync(
                    userId, playerName, invite.HostUserId, invite.HostName, invite.TargetScore);

                invite.GuestUserId = userId;
                invite.GameId = state.GameId;
                await store.SaveAsync(invite);

                return state;
            });

        /// <inheritdoc />
        public Task<InviteResponse> CancelAsync(Guid inviteId, Guid userId) =>
            _locks.RunAsync(inviteId, async () =>
            {
                var invite = await LoadAsync(inviteId);
                if (invite.HostUserId != userId)
                    throw new RequestErrorException(HttpStatusCode.Forbidden, "This is not your invitation");

                if (invite.GameId == null)
                    await store.DeleteAsync(inviteId);

                return CreateResponse(invite, userId);
            });

        private async Task<StoredInvite> LoadAsync(Guid inviteId) =>
            await store.LoadAsync(inviteId)
                ?? throw new EntityNotFoundException("Invite", new() { { "InviteId", inviteId.ToString() } });

        private static InviteResponse CreateResponse(StoredInvite invite, Guid userId) => new(
            invite.Id,
            invite.HostName,
            invite.TargetScore,
            invite.HostUserId == userId,
            invite.GameId != null,
            userId == invite.HostUserId || userId == invite.GuestUserId ? invite.GameId : null);
    }
}

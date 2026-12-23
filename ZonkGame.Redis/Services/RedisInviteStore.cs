using System.Text.Json;

namespace ZonkGameRedis.Services
{
    /// <summary>
    /// An invitation of one person to another
    /// </summary>
    public class StoredInvite
    {
        /// <summary>Identifier of the invitation, whoever knows it can accept it</summary>
        public required Guid Id { get; init; }

        /// <summary>The user who invites</summary>
        public required Guid HostUserId { get; init; }

        /// <summary>The name of the user who invites</summary>
        public required string HostName { get; init; }

        /// <summary>The score to win</summary>
        public required int TargetScore { get; init; }

        /// <summary>The user who accepted the invitation</summary>
        public Guid? GuestUserId { get; set; }

        /// <summary>The game, after the invitation is accepted</summary>
        public Guid? GameId { get; set; }
    }

    public interface IInviteStore
    {
        /// <summary>Save the invitation, it is kept for a day</summary>
        Task SaveAsync(StoredInvite invite);

        /// <summary>Get the invitation or null if there is none</summary>
        Task<StoredInvite?> LoadAsync(Guid inviteId);

        /// <summary>Delete the invitation</summary>
        Task DeleteAsync(Guid inviteId);
    }

    /// <inheritdoc cref="IInviteStore" />
    public class RedisInviteStore(IRedisConnectionProvider redisConnection) : IInviteStore
    {
        /// <inheritdoc />
        public async Task SaveAsync(StoredInvite invite)
        {
            await redisConnection.GetDatabase().StringSetAsync(
                GetKey(invite.Id), JsonSerializer.Serialize(invite), TimeSpan.FromDays(1));
        }

        /// <inheritdoc />
        public async Task<StoredInvite?> LoadAsync(Guid inviteId)
        {
            var json = await redisConnection.GetDatabase().StringGetAsync(GetKey(inviteId));

            return json.HasValue ? JsonSerializer.Deserialize<StoredInvite>(json.ToString()) : null;
        }

        /// <inheritdoc />
        public async Task DeleteAsync(Guid inviteId)
        {
            await redisConnection.GetDatabase().KeyDeleteAsync(GetKey(inviteId));
        }

        private static string GetKey(Guid inviteId) => $"invite:{inviteId}";
    }
}

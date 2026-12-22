namespace ZonkGameApi.Services
{
    /// <summary>
    /// Lets only one action at a time change a game: a double click must not make two moves.
    /// Works within one instance of the API
    /// </summary>
    public class GameLocks
    {
        // A fixed set of locks shared by all games, so nothing has to be cleaned up
        private readonly SemaphoreSlim[] _locks =
            [.. Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1))];

        /// <summary>Runs the action when no other action holds the game</summary>
        public async Task<T> RunAsync<T>(Guid gameId, Func<Task<T>> action)
        {
            var gate = _locks[(uint)gameId.GetHashCode() % _locks.Length];

            await gate.WaitAsync();
            try
            {
                return await action();
            }
            finally
            {
                gate.Release();
            }
        }
    }
}

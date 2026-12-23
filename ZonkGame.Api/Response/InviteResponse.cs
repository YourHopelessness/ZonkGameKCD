namespace ZonkGameApi.Response
{
    /// <summary>
    /// An invitation to a game as the user sees it
    /// </summary>
    /// <param name="InviteId">Identifier of the invitation</param>
    /// <param name="HostName">The name of the user who invites</param>
    /// <param name="TargetScore">The score to win</param>
    /// <param name="IsYours">The user has sent this invitation</param>
    /// <param name="IsAccepted">Somebody has accepted the invitation</param>
    /// <param name="GameId">The game, only for its players and after the invitation is accepted</param>
    public record InviteResponse(
        Guid InviteId, string HostName, int TargetScore, bool IsYours, bool IsAccepted, Guid? GameId);
}

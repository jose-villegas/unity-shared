namespace Shared.Leaderboards
{
    /// <summary>
    /// The best score not yet sent to each board, kept until the leaderboard service has it. A queue for the
    /// service's copy, not a record of the player's own: the best stays the service's to hold.
    /// </summary>
    public interface IUnsentScoreStore
    {
        bool TryLoad(LeaderboardTarget target, out long score);

        void Write(LeaderboardTarget target, long score);

        void Clear(LeaderboardTarget target);
    }
}

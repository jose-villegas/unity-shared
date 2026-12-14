namespace Shared.Leaderboards
{
    /// <summary>
    /// The leaderboards' ids from the Play Console (Play Games Services > Leaderboards). A board without an id leaves the build
    /// that sends to it without an online leaderboard.
    /// </summary>
    public interface ILeaderboardSettings
    {
        /// <summary>The players' board, sent to by release builds.</summary>
        string LiveBoardId { get; }

        /// <summary>The board dev builds send to, their country scores too.</summary>
        string TestBoardId { get; }

        /// <summary>
        /// Whether the country (an ISO 3166 code, <c>BR</c>) is listed for a board of its own, and that board's id:
        /// empty until the board is made in the Play Console.
        /// </summary>
        bool TryGetCountryBoard(string country, out string boardId);
    }
}

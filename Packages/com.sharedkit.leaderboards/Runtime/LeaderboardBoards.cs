namespace Shared.Leaderboards
{
    /// <summary>
    /// Each target's id, and whether a country has a board. Which board a build sends to is the game's to say:
    /// the test one wherever its dev tools can inflate a score.
    /// </summary>
    public static class LeaderboardBoards
    {
        /// <summary>
        /// The target's id in the settings, empty when it has none. A build on the test board sends every score, its
        /// country's too, to the test board.
        /// </summary>
        public static string IdIn(ILeaderboardSettings settings, LeaderboardTarget target)
        {
            if (settings == null)
            {
                return string.Empty;
            }

            if (target.Board == LeaderboardBoard.Test)
            {
                return settings.TestBoardId;
            }

            if (target.IsWorld)
            {
                return settings.LiveBoardId;
            }

            return settings.TryGetCountryBoard(target.Country, out var id) ? id : string.Empty;
        }

        /// <summary>
        /// Whether the country has a board on this build's board: listed with an id, or on the test board listed
        /// at all, since its scores go to the test board.
        /// </summary>
        public static bool HasCountryBoard(ILeaderboardSettings settings, LeaderboardBoard board, string country)
        {
            if (settings == null || string.IsNullOrEmpty(country) || !settings.TryGetCountryBoard(country, out var id))
            {
                return false;
            }

            return board == LeaderboardBoard.Test || !string.IsNullOrWhiteSpace(id);
        }
    }
}

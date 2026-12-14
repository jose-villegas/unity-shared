namespace Shared.Leaderboards
{
    /// <summary>Which leaderboard service a launch uses.</summary>
    public static class PlayGamesLeaderboards
    {
        /// <summary>
        /// Play Games on an Android device when the build's world board has an id and <paramref name="enabled"/>
        /// (false while a bot plays, say); <paramref name="fallback"/> everywhere else, so a build without the Play
        /// Console set up never starts Play Games. Play Games signs in quietly as it is made.
        /// </summary>
        public static ILeaderboardService CreateOr(ILeaderboardService fallback, ILeaderboardSettings settings,
            LeaderboardTargets targets, bool enabled)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (enabled && !string.IsNullOrWhiteSpace(LeaderboardBoards.IdIn(settings, targets.World)))
            {
                var playGames = new PlayGamesLeaderboardService(settings);
                playGames.Start();
                return playGames;
            }
#endif
            return fallback;
        }
    }
}

using System.Collections.Generic;

namespace Shared.Leaderboards
{
    /// <summary>
    /// The boards this launch sends to and the scoreboard reads: the world's, and the player's country's when the
    /// settings give that country a board (<see cref="LeaderboardBoards.HasCountryBoard"/>). Fixed for the launch:
    /// the country is read once.
    /// </summary>
    public sealed class LeaderboardTargets
    {
        private readonly List<LeaderboardTarget> all = new(2);

        public LeaderboardTarget World { get; }

        public bool HasCountry { get; }

        /// <summary>The player's country's board; the world's when <see cref="HasCountry"/> is false.</summary>
        public LeaderboardTarget Country { get; }

        /// <summary>The world's, then the country's when there is one.</summary>
        public IReadOnlyList<LeaderboardTarget> All => all;

        /// <summary>An empty <paramref name="country"/> means no country board; <see cref="For"/> asks the settings.</summary>
        public LeaderboardTargets(LeaderboardBoard board, string country)
        {
            World = LeaderboardTarget.World(board);
            HasCountry = !string.IsNullOrEmpty(country);
            Country = HasCountry ? LeaderboardTarget.In(board, country) : World;
            all.Add(World);
            if (HasCountry)
            {
                all.Add(Country);
            }
        }

        public static LeaderboardTargets For(ILeaderboardSettings settings, LeaderboardBoard board, string country)
        {
            return new LeaderboardTargets(board, LeaderboardBoards.HasCountryBoard(settings, board, country) ? country : string.Empty);
        }
    }
}

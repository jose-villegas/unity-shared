using System;

namespace Shared.Leaderboards
{
    /// <summary>Which leaderboard a score goes to.</summary>
    public enum LeaderboardBoard
    {
        /// <summary>The players' board.</summary>
        Live,

        /// <summary>The board for dev builds, so the whole path can be tried on a device without a dev run reaching the players'.</summary>
        Test,
    }

    /// <summary>Where a score goes: the build's board (<see cref="LeaderboardBoard"/>), the world's or one country's.</summary>
    public readonly struct LeaderboardTarget : IEquatable<LeaderboardTarget>
    {
        private readonly string country;

        public LeaderboardBoard Board { get; }

        /// <summary>The country's ISO 3166 code (<c>BR</c>); empty for the world's board.</summary>
        public string Country => country ?? string.Empty;

        public bool IsWorld => Country.Length == 0;

        private LeaderboardTarget(LeaderboardBoard board, string country)
        {
            Board = board;
            this.country = country ?? string.Empty;
        }

        public static LeaderboardTarget World(LeaderboardBoard board)
        {
            return new LeaderboardTarget(board, string.Empty);
        }

        public static LeaderboardTarget In(LeaderboardBoard board, string country)
        {
            return new LeaderboardTarget(board, country);
        }

        public bool Equals(LeaderboardTarget other)
        {
            return Board == other.Board && string.Equals(Country, other.Country, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return obj is LeaderboardTarget other && Equals(other);
        }

        public override int GetHashCode()
        {
            return ((int)Board * 397) ^ StringComparer.Ordinal.GetHashCode(Country);
        }

        /// <summary><c>Live</c> for the world's board, <c>Live/BR</c> for a country's: how it is logged and kept.</summary>
        public override string ToString()
        {
            return IsWorld ? Board.ToString() : Board + "/" + Country;
        }
    }
}

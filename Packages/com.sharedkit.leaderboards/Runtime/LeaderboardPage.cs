using System;
using System.Collections.Generic;

namespace Shared.Leaderboards
{
    /// <summary>Which scores a page holds: the service's own time spans, so nothing is counted by the game.</summary>
    public enum LeaderboardSpan
    {
        Today,
        Week,
        AllTime,
    }

    /// <summary>How a page's loading went.</summary>
    public enum LeaderboardStatus
    {
        /// <summary>The page came back; it may have no rows.</summary>
        Loaded,

        /// <summary>The player isn't signed in, and the service shows the board only to those who are.</summary>
        SignedOut,

        /// <summary>The service couldn't be reached, or answered with an error.</summary>
        Failed,

        /// <summary>There is no board here: no service, or none set up for this build.</summary>
        Unavailable,
    }

    /// <summary>One player's place on a page: their rank, their name and the value the board ranks.</summary>
    public readonly struct LeaderboardRow
    {
        public long Rank { get; }

        /// <summary>The player's name on the service, empty when it couldn't be read.</summary>
        public string Name { get; }

        public long Value { get; }

        /// <summary>Whether the row is the player's own.</summary>
        public bool IsPlayer { get; }

        public LeaderboardRow(long rank, string name, long value, bool isPlayer)
        {
            Rank = rank;
            Name = name ?? string.Empty;
            Value = value;
            IsPlayer = isPlayer;
        }
    }

    /// <summary>
    /// A page of the board: the top rows in rank order, and the player's own row wherever they stand, which may be
    /// among the top rows or far below them.
    /// </summary>
    public sealed class LeaderboardPage
    {
        public LeaderboardStatus Status { get; }

        public IReadOnlyList<LeaderboardRow> Rows { get; }

        /// <summary>Whether the player has a score on this board.</summary>
        public bool HasPlayer { get; }

        public LeaderboardRow Player { get; }

        public LeaderboardPage(IReadOnlyList<LeaderboardRow> rows, bool hasPlayer, LeaderboardRow player)
            : this(LeaderboardStatus.Loaded, rows, hasPlayer, player)
        {
        }

        private LeaderboardPage(LeaderboardStatus status, IReadOnlyList<LeaderboardRow> rows, bool hasPlayer, LeaderboardRow player)
        {
            Status = status;
            Rows = rows ?? Array.Empty<LeaderboardRow>();
            HasPlayer = hasPlayer;
            Player = player;
        }

        /// <summary>A page that didn't load, for this reason.</summary>
        public static LeaderboardPage Without(LeaderboardStatus status)
        {
            return new LeaderboardPage(status, Array.Empty<LeaderboardRow>(), false, default);
        }
    }
}

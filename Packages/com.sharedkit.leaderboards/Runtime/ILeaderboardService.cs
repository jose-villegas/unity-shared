using System;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Leaderboards
{
    /// <summary>
    /// The seam a leaderboard service (Google Play Games) plugs into: the game sends scores to it, and its
    /// scoreboard reads it. The service keeps each player's best, so a score lower than one already
    /// there changes nothing. <see cref="NoLeaderboardService"/> stands in where there is none.
    /// </summary>
    public interface ILeaderboardService
    {
        /// <summary>Whether this build has an online board at all; without one the scoreboard has no tabs.</summary>
        bool HasBoard { get; }

        /// <summary>Whether the player is signed in to the service, which scores can only be sent while they are.</summary>
        bool SignedIn { get; }

        /// <summary>Raised when <see cref="SignedIn"/> changes.</summary>
        event Action<bool> SignedInChanged;

        /// <summary>The sign-in the player asks for; true once signed in.</summary>
        Task<bool> SignInAsync(CancellationToken ct);

        /// <summary>
        /// Sends a value, the number the board ranks (higher better). True once the service has it; false when it couldn't be sent (offline, not signed in), for
        /// the caller to send again later.
        /// </summary>
        Task<bool> SubmitAsync(LeaderboardTarget target, long value, CancellationToken ct);

        /// <summary>
        /// Reads the top <paramref name="count"/> rows of <paramref name="span"/> on the target, with the player's own
        /// row wherever they stand. A page that couldn't be read says why (<see cref="LeaderboardPage.Status"/>) rather
        /// than throwing.
        /// </summary>
        Task<LeaderboardPage> LoadAsync(LeaderboardTarget target, LeaderboardSpan span, int count, CancellationToken ct);
    }
}

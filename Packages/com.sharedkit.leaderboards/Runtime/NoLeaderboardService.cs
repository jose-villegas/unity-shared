using System;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Leaderboards
{
    /// <summary>
    /// Where there is no leaderboard (web, Windows, the Editor, a phone build before Play Games is set up): no one
    /// signs in, and a value goes nowhere and counts as sent, so nothing waits to be sent again. Given a sample page
    /// it has a board showing it, so the game's scoreboard can be seen and tried without a device (the game gives one
    /// in the Editor and dev builds, none in release); without one it has no board.
    /// </summary>
    public sealed class NoLeaderboardService : ILeaderboardService
    {
        private readonly Func<LeaderboardTarget, LeaderboardSpan, int, LeaderboardPage> sample;

        public bool HasBoard => sample != null;

        public bool SignedIn => false;

        // Never raised: no one signs in here.
        public event Action<bool> SignedInChanged
        {
            add { }
            remove { }
        }

        /// <summary>
        /// <paramref name="sample"/> makes the page the board shows, from the target, the span and the rows asked
        /// for; null leaves it without a board.
        /// </summary>
        public NoLeaderboardService(Func<LeaderboardTarget, LeaderboardSpan, int, LeaderboardPage> sample = null)
        {
            this.sample = sample;
        }

        public Task<bool> SignInAsync(CancellationToken ct)
        {
            return Task.FromResult(false);
        }

        public Task<bool> SubmitAsync(LeaderboardTarget target, long value, CancellationToken ct)
        {
            LeaderboardLog.LogInfo($"No leaderboard: {value} to {target} goes nowhere");
            return Task.FromResult(true);
        }

        public Task<LeaderboardPage> LoadAsync(LeaderboardTarget target, LeaderboardSpan span, int count, CancellationToken ct)
        {
            return Task.FromResult(HasBoard ? sample(target, span, count) : LeaderboardPage.Without(LeaderboardStatus.Unavailable));
        }
    }
}

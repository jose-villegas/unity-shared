using System;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Leaderboards
{
    /// <summary>
    /// Sends each finished round's score to the leaderboard: the world's board and, when the player's country has
    /// one, the country's (<see cref="LeaderboardTargets"/>). The service keeps each player's best, so sending every
    /// round costs nothing. For each board the score is kept as the best unsent one (<see cref="IUnsentScoreStore"/>)
    /// before it goes, and let go once the service has it, so one that can't be sent goes again once the player is
    /// signed in, at this launch or a later one. Bots never send: the HUD records only the player's rounds.
    /// </summary>
    public sealed class LeaderboardSubmitter : IDisposable
    {
        private readonly ILeaderboardService service;
        private readonly IUnsentScoreStore unsent;
        private readonly LeaderboardTargets targets;
        private readonly CancellationTokenSource lifetime = new();

        /// <summary>Raised when a board has a score (the service took it), so a scoreboard showing that board can load it again.</summary>
        public event Action<LeaderboardTarget> Sent;

        public LeaderboardSubmitter(ILeaderboardService service, IUnsentScoreStore unsent, LeaderboardTargets targets)
        {
            this.service = service;
            this.unsent = unsent;
            this.targets = targets;
            this.service.SignedInChanged += OnSignedInChanged;
            if (service.SignedIn)
            {
                SendKept();
            }
        }

        public void Dispose()
        {
            service.SignedInChanged -= OnSignedInChanged;
            lifetime.Cancel();
            lifetime.Dispose();
        }

        public void Submit(long score)
        {
            if (score <= 0)
            {
                return;
            }

            foreach (var target in targets.All)
            {
                long best;
                try
                {
                    best = KeepBest(target, score);
                }
                catch (Exception exception)
                {
                    LeaderboardLog.LogWarn($"Keeping the score failed, sending it anyway: {exception.Message}");
                    best = score;
                }

                _ = SendAsync(target, best);
            }
        }

        private void OnSignedInChanged(bool signedIn)
        {
            if (signedIn)
            {
                SendKept();
            }
        }

        // A score kept for a board this launch doesn't send to (the other build's, or a country the phone has left)
        // stays where it is.
        private void SendKept()
        {
            foreach (var target in targets.All)
            {
                if (unsent.TryLoad(target, out var score))
                {
                    _ = SendAsync(target, score);
                }
            }
        }

        // Returns the best score for this board, kept or new, as the one worth sending.
        private long KeepBest(LeaderboardTarget target, long score)
        {
            if (unsent.TryLoad(target, out var kept) && kept >= score)
            {
                return kept;
            }

            unsent.Write(target, score);
            return score;
        }

        private async Task SendAsync(LeaderboardTarget target, long score)
        {
            bool sent;
            try
            {
                sent = await service.SubmitAsync(target, score, lifetime.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                LeaderboardLog.LogWarn($"Sending to {target} failed, kept for later: {exception.Message}");
                return;
            }

            if (!sent || lifetime.IsCancellationRequested)
            {
                return;
            }

            // Only a kept score no better than this one is done with: a better one may have come in meanwhile.
            if (unsent.TryLoad(target, out var kept) && kept <= score)
            {
                unsent.Clear(target);
            }

            Sent?.Invoke(target);
        }
    }
}

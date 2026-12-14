#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GooglePlayGames;
using GooglePlayGames.BasicApi;
using UnityEngine;
using UnityEngine.SocialPlatforms;

namespace Shared.Leaderboards
{
    /// <summary>
    /// The leaderboard through Google Play Games Services (the Play Games plugin for Unity, v2). <see cref="Start"/>
    /// activates the plugin and signs the player in without a prompt, as Play Games v2 does for a player with a
    /// Play Games profile; <see cref="SignInAsync"/> is the sign-in the player asks for. A value is sent and the
    /// board read only while signed in: a page is the board's public top scores over the span, the player's own
    /// score from the same answer, and the players' names, read in a second call. The plugin raises its callbacks on
    /// Unity's main thread; a page it hasn't answered within <see cref="LoadTimeoutSeconds"/> counts as no
    /// connection. Used on an Android device only, and only when the build's board has an id
    /// (<see cref="PlayGamesLeaderboards"/>), so a build without the Play Console set up never starts Play Games.
    /// </summary>
    public sealed class PlayGamesLeaderboardService : ILeaderboardService
    {
        private const float LoadTimeoutSeconds = 10f;

        private readonly ILeaderboardSettings settings;
        private bool signedIn;

        public event Action<bool> SignedInChanged;

        public bool HasBoard => true;

        public bool SignedIn => signedIn;

        public PlayGamesLeaderboardService(ILeaderboardSettings settings)
        {
            this.settings = settings;
        }

        /// <summary>Activates the plugin and signs in quietly, once at launch.</summary>
        public void Start()
        {
            PlayGamesPlatform.Activate();
            PlayGamesPlatform.Instance.Authenticate(OnSignIn);
        }

        public Task<bool> SignInAsync(CancellationToken ct)
        {
            if (signedIn)
            {
                return Task.FromResult(true);
            }

            var done = new TaskCompletionSource<bool>();
            PlayGamesPlatform.Instance.ManuallyAuthenticate(status =>
            {
                OnSignIn(status);
                done.TrySetResult(status == SignInStatus.Success);
            });
            return WithCancellation(done.Task, ct);
        }

        public Task<bool> SubmitAsync(LeaderboardTarget target, long value, CancellationToken ct)
        {
            if (!signedIn)
            {
                return Task.FromResult(false);
            }

            var id = LeaderboardBoards.IdIn(settings, target);
            if (string.IsNullOrWhiteSpace(id))
            {
                LeaderboardLog.LogWarn($"No id for the {target} board in the leaderboard settings: nothing sent");
                return Task.FromResult(false);
            }

            var done = new TaskCompletionSource<bool>();
            PlayGamesPlatform.Instance.ReportScore(value, id, sent => done.TrySetResult(sent));
            return WithCancellation(done.Task, ct);
        }

        public async Task<LeaderboardPage> LoadAsync(LeaderboardTarget target, LeaderboardSpan span, int count, CancellationToken ct)
        {
            if (!signedIn)
            {
                return LeaderboardPage.Without(LeaderboardStatus.SignedOut);
            }

            var id = LeaderboardBoards.IdIn(settings, target);
            if (string.IsNullOrWhiteSpace(id))
            {
                return LeaderboardPage.Without(LeaderboardStatus.Unavailable);
            }

            // The plugin may never call back, so a page that takes too long is given up on.
            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
            waiting.CancelAfter(TimeSpan.FromSeconds(LoadTimeoutSeconds));
            LeaderboardScoreData scores;
            IScore[] top;
            Dictionary<string, string> names;
            try
            {
                var loaded = new TaskCompletionSource<LeaderboardScoreData>();
                PlayGamesPlatform.Instance.LoadScores(id, LeaderboardStart.TopScores, count, LeaderboardCollection.Public,
                    TimeSpanOf(span), data => loaded.TrySetResult(data));
                scores = await WithCancellation(loaded.Task, waiting.Token);
                if (scores == null || !scores.Valid)
                {
                    LeaderboardLog.LogWarn($"Play Games couldn't load the {target} board: {scores?.Status}");
                    return LeaderboardPage.Without(LeaderboardStatus.Failed);
                }

                top = scores.Scores ?? Array.Empty<IScore>();
                names = await NamesAsync(top, waiting.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                LeaderboardLog.LogWarn($"Play Games didn't answer for the {target} board in {LoadTimeoutSeconds} s");
                return LeaderboardPage.Without(LeaderboardStatus.Failed);
            }

            var self = PlayGamesPlatform.Instance.localUser.id;
            var rows = new List<LeaderboardRow>(top.Length);
            foreach (var score in top)
            {
                var mine = score.userID == self;
                names.TryGetValue(score.userID ?? string.Empty, out var name);
                rows.Add(new LeaderboardRow(score.rank, mine ? PlayGamesPlatform.Instance.GetUserDisplayName() : name, score.value, mine));
            }

            var own = scores.PlayerScore;
            if (own == null || own.rank <= 0)
            {
                return new LeaderboardPage(rows, false, default);
            }

            var player = new LeaderboardRow(own.rank, PlayGamesPlatform.Instance.GetUserDisplayName(), own.value, true);
            return new LeaderboardPage(rows, true, player);
        }

        private static LeaderboardTimeSpan TimeSpanOf(LeaderboardSpan span)
        {
            return span switch
            {
                LeaderboardSpan.Today => LeaderboardTimeSpan.Daily,
                LeaderboardSpan.Week => LeaderboardTimeSpan.Weekly,
                _ => LeaderboardTimeSpan.AllTime,
            };
        }

        private static async Task<T> WithCancellation<T>(Task<T> task, CancellationToken ct)
        {
            var cancelled = new TaskCompletionSource<bool>();
            using (ct.Register(() => cancelled.TrySetResult(true)))
            {
                if (await Task.WhenAny(task, cancelled.Task) != task)
                {
                    throw new OperationCanceledException(ct);
                }
            }

            return await task;
        }

        // A score carries its player's id, not their name. The plugin answers only once it has heard back about every
        // id, so with none it would never answer: an empty page asks for nothing.
        private static async Task<Dictionary<string, string>> NamesAsync(IReadOnlyList<IScore> scores, CancellationToken ct)
        {
            var names = new Dictionary<string, string>();
            var ids = new List<string>(scores.Count);
            foreach (var score in scores)
            {
                if (!string.IsNullOrEmpty(score.userID) && !ids.Contains(score.userID))
                {
                    ids.Add(score.userID);
                }
            }

            if (ids.Count == 0)
            {
                return names;
            }

            var loaded = new TaskCompletionSource<IUserProfile[]>();
            PlayGamesPlatform.Instance.LoadUsers(ids.ToArray(), users => loaded.TrySetResult(users));
            var profiles = await WithCancellation(loaded.Task, ct);
            foreach (var profile in profiles ?? Array.Empty<IUserProfile>())
            {
                if (profile != null && !string.IsNullOrEmpty(profile.id))
                {
                    names[profile.id] = profile.userName;
                }
            }

            return names;
        }

        // The launch sign-in and one the player asks for can overlap; a failure answering late mustn't undo a success.
        private void OnSignIn(SignInStatus status)
        {
            if (status == SignInStatus.Success && !signedIn)
            {
                signedIn = true;
                SignedInChanged?.Invoke(true);
            }

            LeaderboardLog.LogInfo($"Play Games sign-in: {status}");
        }
    }
}
#endif

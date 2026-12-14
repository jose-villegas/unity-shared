using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Leaderboards
{
    /// <summary>Which of the game's boards a scoreboard shows: the world's, or the player's country's.</summary>
    public enum LeaderboardRegion
    {
        World,
        Country,
    }

    /// <summary>What a scoreboard shows for the page asked for: its rows, or one line in their place.</summary>
    public enum LeaderboardShowing
    {
        /// <summary>The page is on its way.</summary>
        Loading,

        /// <summary>The page's rows (<see cref="LeaderboardShown.Rows"/>).</summary>
        Rows,

        /// <summary>The player isn't signed in: the place to offer the sign-in (<see cref="LeaderboardBrowser.SignIn"/>).</summary>
        SignedOut,

        /// <summary>The page couldn't be read: no connection, or the service failed.</summary>
        Offline,

        /// <summary>No board here: the service has none for this build or device.</summary>
        Unavailable,

        /// <summary>The board has no scores yet.</summary>
        Empty,
    }

    /// <summary>What a scoreboard is to show, as <see cref="LeaderboardBrowser.Shown"/> gives it.</summary>
    public readonly struct LeaderboardShown
    {
        private static readonly LeaderboardRow[] None = Array.Empty<LeaderboardRow>();

        private readonly IReadOnlyList<LeaderboardRow> rows;

        public LeaderboardRegion Region { get; }

        public LeaderboardSpan Span { get; }

        /// <summary>The board the page is from.</summary>
        public LeaderboardTarget Target { get; }

        public LeaderboardShowing Showing { get; }

        /// <summary>The top rows, best first; empty unless <see cref="Showing"/> is <see cref="LeaderboardShowing.Rows"/>.</summary>
        public IReadOnlyList<LeaderboardRow> Rows => rows ?? None;

        /// <summary>Where the player's own row is in <see cref="Rows"/>; -1 when not among them.</summary>
        public int PlayerIndex { get; }

        /// <summary>Whether the player stands below the rows, with their row in <see cref="Pinned"/>.</summary>
        public bool HasPinned { get; }

        /// <summary>The player's own row from below the list, when <see cref="HasPinned"/>.</summary>
        public LeaderboardRow Pinned { get; }

        public LeaderboardShown(LeaderboardRegion region, LeaderboardSpan span, LeaderboardTarget target, LeaderboardShowing showing,
            IReadOnlyList<LeaderboardRow> rows = null, int playerIndex = -1, bool hasPinned = false, LeaderboardRow pinned = default)
        {
            Region = region;
            Span = span;
            Target = target;
            Showing = showing;
            this.rows = rows;
            PlayerIndex = playerIndex;
            HasPinned = hasPinned;
            Pinned = pinned;
        }
    }

    /// <summary>
    /// What a scoreboard does, apart from how it looks and what its lines say. While open, it loads the page of the
    /// board and span chosen (the world's and all time at first) through <see cref="ILeaderboardService"/> and says
    /// what to show (<see cref="Shown"/>): a loading line meanwhile, then the page's rows, the player's own found in
    /// them or pinned from below; or one line in their place: signed out, offline (a load that failed or threw), no
    /// board here, or no scores yet. The country's board is chosen only where the player's country has one. It loads
    /// again when the player signs in and, given the game's submitter, when a score reaches the board shown. Only the
    /// answer for the page last asked for is shown, and none once closed or disposed. The game writes each
    /// <see cref="LeaderboardShown"/> in its own words and rows; <see cref="Last"/> is there to write it again (in a
    /// new language, say).
    /// </summary>
    public sealed class LeaderboardBrowser : IDisposable
    {
        private readonly ILeaderboardService service;
        private readonly LeaderboardTargets targets;
        private readonly LeaderboardSubmitter submitter;
        private readonly int rowCount;
        private readonly CancellationTokenSource lifetime = new();

        private int asked;
        private bool disposed;

        /// <summary>Raised with each thing to show, the loading line included.</summary>
        public event Action<LeaderboardShown> Shown;

        public LeaderboardRegion Region { get; private set; } = LeaderboardRegion.World;

        public LeaderboardSpan Span { get; private set; } = LeaderboardSpan.AllTime;

        public bool IsOpen { get; private set; }

        /// <summary>What was last shown, to write again.</summary>
        public LeaderboardShown Last { get; private set; }

        /// <summary>The board of the region chosen.</summary>
        public LeaderboardTarget Target => Region == LeaderboardRegion.Country ? targets.Country : targets.World;

        /// <param name="rowCount">How many of the top rows a page asks for.</param>
        /// <param name="submitter">The game's, to load the board shown again when a score reaches it; null not to.</param>
        public LeaderboardBrowser(ILeaderboardService service, LeaderboardTargets targets, int rowCount, LeaderboardSubmitter submitter = null)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
            this.targets = targets ?? throw new ArgumentNullException(nameof(targets));
            this.rowCount = rowCount;
            this.submitter = submitter;
            service.SignedInChanged += OnSignedInChanged;
            if (submitter != null)
            {
                submitter.Sent += OnSent;
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            IsOpen = false;
            service.SignedInChanged -= OnSignedInChanged;
            if (submitter != null)
            {
                submitter.Sent -= OnSent;
            }

            lifetime.Cancel();
            lifetime.Dispose();
        }

        /// <summary>Starts showing: loads the page of the board and span chosen last.</summary>
        public void Open()
        {
            if (disposed)
            {
                return;
            }

            IsOpen = true;
            Load();
        }

        /// <summary>Stops showing: an answer still on its way is dropped.</summary>
        public void Close()
        {
            IsOpen = false;
            asked++;
        }

        /// <summary>Shows a region's board; the country's only where the player's country has one. Ignored while closed.</summary>
        public void Choose(LeaderboardRegion region)
        {
            if (!IsOpen || (region == LeaderboardRegion.Country && !targets.HasCountry))
            {
                return;
            }

            Region = region;
            Load();
        }

        /// <summary>Shows a span of the board: today, the week or all time. Ignored while closed.</summary>
        public void Choose(LeaderboardSpan span)
        {
            if (!IsOpen)
            {
                return;
            }

            Span = span;
            Load();
        }

        /// <summary>Loads the page shown again, while open.</summary>
        public void Reload()
        {
            if (IsOpen)
            {
                Load();
            }
        }

        /// <summary>The sign-in the player asked for. One that succeeds raises SignedInChanged, which loads the page again.</summary>
        public async void SignIn()
        {
            if (disposed)
            {
                return;
            }

            try
            {
                await service.SignInAsync(lifetime.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                LeaderboardLog.LogWarn("The sign-in failed: " + exception.Message);
            }
        }

        private void Load()
        {
            var question = ++asked;
            var target = Target;
            Show(new LeaderboardShown(Region, Span, target, LeaderboardShowing.Loading));
            _ = LoadAsync(question, Region, Span, target);
        }

        private async Task LoadAsync(int question, LeaderboardRegion region, LeaderboardSpan span, LeaderboardTarget target)
        {
            LeaderboardPage page;
            try
            {
                page = await service.LoadAsync(target, span, rowCount, lifetime.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                LeaderboardLog.LogWarn("The scoreboard couldn't load: " + exception.Message);
                page = LeaderboardPage.Without(LeaderboardStatus.Failed);
            }

            if (question != asked || !IsOpen || page == null)
            {
                return;
            }

            // Nothing awaits this task, so a handler's exception thrown here would vanish with it, the panel left
            // loading; it is logged instead.
            try
            {
                Show(Read(region, span, target, page));
            }
            catch (Exception exception)
            {
                LeaderboardLog.LogWarn("A Shown handler failed: " + exception);
            }
        }

        private static LeaderboardShown Read(LeaderboardRegion region, LeaderboardSpan span, LeaderboardTarget target, LeaderboardPage page)
        {
            switch (page.Status)
            {
                case LeaderboardStatus.SignedOut:
                    return new LeaderboardShown(region, span, target, LeaderboardShowing.SignedOut);
                case LeaderboardStatus.Failed:
                    return new LeaderboardShown(region, span, target, LeaderboardShowing.Offline);
                case LeaderboardStatus.Unavailable:
                    return new LeaderboardShown(region, span, target, LeaderboardShowing.Unavailable);
            }

            var playerIndex = -1;
            for (var i = 0; i < page.Rows.Count; i++)
            {
                if (page.Rows[i].IsPlayer)
                {
                    playerIndex = i;
                    break;
                }
            }

            if (page.Rows.Count == 0 && !page.HasPlayer)
            {
                return new LeaderboardShown(region, span, target, LeaderboardShowing.Empty);
            }

            var pinned = page.HasPlayer && playerIndex < 0;
            return new LeaderboardShown(region, span, target, LeaderboardShowing.Rows, page.Rows, playerIndex, pinned,
                pinned ? page.Player : default);
        }

        private void Show(LeaderboardShown shown)
        {
            Last = shown;
            Shown?.Invoke(shown);
        }

        private void OnSignedInChanged(bool signedIn)
        {
            if (signedIn && IsOpen)
            {
                Load();
            }
        }

        private void OnSent(LeaderboardTarget target)
        {
            if (IsOpen && target.Equals(Target))
            {
                Load();
            }
        }
    }
}

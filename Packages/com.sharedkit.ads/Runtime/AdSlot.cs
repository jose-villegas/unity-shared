using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Shared.Ads
{
    /// <summary>
    /// One kind of ad, over any SDK: it keeps one loaded and loads the next after each is shown or fails to. An ad
    /// asked for before one has loaded waits for it, up to a time. A load that fails is tried again later, longer
    /// after each failure in a row.
    /// </summary>
    internal sealed class AdSlot<TAd> : IDisposable where TAd : class
    {
        private const float FirstRetrySeconds = 15f;
        private const float LongestRetrySeconds = 240f;

        private readonly AdKind kind;
        private readonly Action<Action<TAd, string>> load;
        private readonly Func<TAd, bool> canShow;
        private readonly Func<TAd, Task<AdResult>> play;
        private readonly Action<TAd> destroy;
        private readonly Action<float, Action> later;

        private bool open;
        private bool loading;
        private bool retrying;
        private int failures;
        private TAd ad;

        private bool Ready => ad != null && canShow(ad);

        /// <summary>
        /// <paramref name="load"/> answers with an ad, or with null and why not; <paramref name="play"/> shows one
        /// and returns once it's gone; <paramref name="later"/> calls back after so many seconds.
        /// </summary>
        internal AdSlot(
            AdKind kind,
            Action<Action<TAd, string>> load,
            Func<TAd, bool> canShow,
            Func<TAd, Task<AdResult>> play,
            Action<TAd> destroy,
            Action<float, Action> later)
        {
            this.kind = kind;
            this.load = load;
            this.canShow = canShow;
            this.play = play;
            this.destroy = destroy;
            this.later = later;
        }

        public void Dispose()
        {
            open = false;
            Drop();
        }

        /// <summary>Starts loading, once the SDK is ready for it.</summary>
        internal void Open()
        {
            open = true;
            Load();
        }

        internal async Task<AdResult> ShowAsync(float timeout, CancellationToken ct)
        {
            Load();
            var deadline = Time.realtimeSinceStartup + timeout;
            while (!Ready && Time.realtimeSinceStartup < deadline)
            {
                ct.ThrowIfCancellationRequested();

                // On Unity's main thread this comes back a frame later.
                await Task.Yield();
            }

            ct.ThrowIfCancellationRequested();
            if (!Ready)
            {
                AdLog.LogWarn($"No {kind} ad loaded within {timeout} s");
                return AdResult.Unavailable;
            }

            var shown = ad;
            ad = null;
            try
            {
                return await play(shown);
            }
            finally
            {
                destroy(shown);
                Load();
            }
        }

        private void Load()
        {
            if (!open || loading || Ready)
            {
                return;
            }

            loading = true;
            load(OnLoaded);
        }

        private void OnLoaded(TAd loaded, string error)
        {
            loading = false;
            if (loaded == null)
            {
                AdLog.LogWarn($"{kind} ad failed to load: {error}");
                RetryLater();
                return;
            }

            failures = 0;
            Drop();
            if (open)
            {
                ad = loaded;
            }
            else
            {
                destroy(loaded);
            }
        }

        private void RetryLater()
        {
            if (retrying)
            {
                return;
            }

            retrying = true;
            var seconds = Mathf.Min(FirstRetrySeconds * Mathf.Pow(2f, failures), LongestRetrySeconds);
            failures++;
            later(seconds, () =>
            {
                retrying = false;
                Load();
            });
        }

        private void Drop()
        {
            if (ad != null)
            {
                destroy(ad);
                ad = null;
            }
        }
    }
}

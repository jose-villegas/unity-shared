using System;
using System.Threading;
using System.Threading.Tasks;
using GoogleMobileAds.Api;

namespace Shared.Ads
{
    /// <summary>
    /// Ads through Google Mobile Ads (AdMob). <see cref="Start"/> starts the SDK and loads one ad of each kind, so
    /// that asking for one rarely waits; one that still isn't loaded is waited for, up to the time given, then reads
    /// as <see cref="AdResult.Unavailable"/>. For an Android device.
    /// </summary>
    public sealed class AdMobAdService : IAdService, IDisposable
    {
        private readonly float loadTimeout;
        private readonly AdSlot<InterstitialAd> interstitial;
        private readonly AdSlot<RewardedAd> rewarded;

        /// <summary><paramref name="loadTimeout"/> is in unscaled seconds.</summary>
        public AdMobAdService(AdMobUnits units, float loadTimeout)
        {
            this.loadTimeout = loadTimeout;
            interstitial = new AdSlot<InterstitialAd>(
                AdKind.Interstitial,
                loaded => InterstitialAd.Load(
                    units.Interstitial, new AdRequest(), (ad, error) => loaded(error == null ? ad : null, $"{error}")),
                ad => ad.CanShowAd(),
                Play,
                ad => ad.Destroy(),
                Later);
            rewarded = new AdSlot<RewardedAd>(
                AdKind.Rewarded,
                loaded => RewardedAd.Load(
                    units.Rewarded, new AdRequest(), (ad, error) => loaded(error == null ? ad : null, $"{error}")),
                ad => ad.CanShowAd(),
                Play,
                ad => ad.Destroy(),
                Later);
        }

        /// <summary>Starts the SDK and loads the first ads, once at launch.</summary>
        public void Start()
        {
            // Callbacks otherwise arrive on Android's threads, where nothing of Unity may be touched.
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            MobileAds.Initialize(_ =>
            {
                interstitial.Open();
                rewarded.Open();
            });
        }

        public void Dispose()
        {
            interstitial.Dispose();
            rewarded.Dispose();
        }

        public async Task<AdResult> ShowAsync(AdKind kind, CancellationToken ct)
        {
            var result = kind == AdKind.Rewarded
                ? await rewarded.ShowAsync(loadTimeout, ct)
                : await interstitial.ShowAsync(loadTimeout, ct);
            AdLog.LogInfo($"{kind}: {result}");
            return result;
        }

        // Asked for on Unity's main thread, so it comes back there.
        private static async void Later(float seconds, Action call)
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            call();
        }

        // The SDK decides when an interstitial may be closed, so closing it is having watched it.
        private static Task<AdResult> Play(InterstitialAd ad)
        {
            var done = new TaskCompletionSource<AdResult>();
            ad.OnAdFullScreenContentClosed += () => done.TrySetResult(AdResult.Watched);
            ad.OnAdFullScreenContentFailed += error =>
            {
                AdLog.LogWarn($"Interstitial ad failed to show: {error.GetMessage()}");
                done.TrySetResult(AdResult.Unavailable);
            };
            ad.Show();
            return done.Task;
        }

        private static Task<AdResult> Play(RewardedAd ad)
        {
            var done = new TaskCompletionSource<AdResult>();
            var earned = false;
            ad.OnAdFullScreenContentClosed += () => done.TrySetResult(earned ? AdResult.Watched : AdResult.Skipped);
            ad.OnAdFullScreenContentFailed += error =>
            {
                AdLog.LogWarn($"Rewarded ad failed to show: {error.GetMessage()}");
                done.TrySetResult(earned ? AdResult.Watched : AdResult.Unavailable);
            };
            ad.Show(_ => earned = true);
            return done.Task;
        }
    }
}

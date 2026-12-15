# Ads

Full-screen ads behind one call, through Google Mobile Ads (AdMob).

- **Two kinds.** `AdKind.Interstitial` is a short ad the player may close after a few seconds; closed, it counts as
  watched. `AdKind.Rewarded` is longer and must be watched through: closed early, it earns nothing. How long each runs
  is AdMob's to say; an account's blocking controls cap the seconds before an ad can be skipped, for each kind.
- **Showing one.** `IAdService.ShowAsync(kind, ct)` returns once the ad is gone, with how it ended: `Watched`,
  `Skipped` or `Unavailable` (none to serve, none loaded in time, an SDK error). Cancelling stops the wait for one to
  load; an ad already up plays to its end.
- **What it costs.** `AdRules` has the two usual bargains, neither of which throws. `PassAsync` is a toll on something
  the player already has: only a skip costs it, since an ad that can't be shown isn't their doing. `EarnAsync` is the
  price of something extra: it needs the ad watched. Both are false once the screen that asked is gone
  (`ct`). `NeedsAd(freeUses, used)` says whether the next use costs an ad, the first few being free.
- **Loading.** `AdMobAdService` keeps one ad of each kind loaded from launch and loads the next after each is shown.
  An ad asked for before one has loaded waits up to the time it was given, in unscaled seconds. A load that fails
  (offline, say) is tried again by itself, from 15 seconds later to every 4 minutes while it keeps failing.
- **Test ads.** `AdMobUnits` holds the account's two ad units. An empty one plays Google's test ads, and
  `AdMobUnits.TestAds` plays them for both: use it in a developer's build, where a live ad is a click on your own.
- **No ads here.** `NoAdService` counts every ad as watched: for the Editor, the web, or a game that plays itself.
- **Logging** goes through `AdLog.Info` and `.Warn`, which the game may point at its own logger; by default they go to
  the Unity console.

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.Ads` | `IAdService`, `AdKind`, `AdResult`, `AdRules`, `NoAdService`, `AdLog` |
| `Shared.Ads.AdMob` | `AdMobAdService`, `AdMobUnits`; compiled for Android and the Editor, and only with `com.google.ads.mobile` in the project |
| `Shared.Ads.Tests` | EditMode tests |

## Setting up AdMob

Add `com.google.ads.mobile` from OpenUPM to the project's `Packages/manifest.json` (its registry is
`https://package.openupm.com`), then put the app ID in Assets > Google Mobile Ads > Settings. Without an app ID an
Android build closes as it opens; Google publishes a sample one for trying it out. The package is written against
11.7.0.

Players in the EEA, the UK and Switzerland must be asked for consent before live ads; the package doesn't ask.

## Wiring it in a game

```csharp
IAdService CreateAds()
{
#if UNITY_ANDROID && !UNITY_EDITOR
    var units = devBuild ? AdMobUnits.TestAds : new AdMobUnits(settings.InterstitialUnit, settings.RewardedUnit);
    var ads = new AdMobAdService(units, loadTimeout: 3f);
    ads.Start();    // once, at launch; Dispose() it as the app goes
    return ads;
#else
    return new NoAdService();
#endif
}

// A retry: free a few times, then for a short ad.
if (!AdRules.NeedsAd(freeUses: 3, retriesUsed) || await ads.PassAsync(AdKind.Interstitial, ct))
{
    Retry();
}

// A retry with something extra, for a full ad.
if (await ads.EarnAsync(AdKind.Rewarded, ct))
{
    RetryWithBonus();
}
```

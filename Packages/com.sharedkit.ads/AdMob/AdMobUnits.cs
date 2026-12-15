namespace Shared.Ads
{
    /// <summary>
    /// The ad units of a game's AdMob account, on Android. An empty one plays Google's test ads, as both do in a
    /// build given <see cref="TestAds"/>.
    /// </summary>
    public readonly struct AdMobUnits
    {
        // Google's published test units: they serve test ads to any app, and clicking one can't get an account banned.
        private const string TestInterstitial = "ca-app-pub-3940256099942544/1033173712";
        private const string TestRewarded = "ca-app-pub-3940256099942544/5224354917";

        public readonly string Interstitial;
        public readonly string Rewarded;

        /// <summary>Google's test ads, whatever the units: for a developer's build, where a live ad is one of our own clicks.</summary>
        public static AdMobUnits TestAds => new(null, null);

        public AdMobUnits(string interstitial, string rewarded)
        {
            Interstitial = string.IsNullOrWhiteSpace(interstitial) ? TestInterstitial : interstitial;
            Rewarded = string.IsNullOrWhiteSpace(rewarded) ? TestRewarded : rewarded;
        }
    }
}

namespace Shared.Ads
{
    /// <summary>What an ad asks of the player. How long each runs is the ad network's to say.</summary>
    public enum AdKind
    {
        /// <summary>A short ad the player may close after a few seconds; closed, it counts as watched.</summary>
        Interstitial,

        /// <summary>A longer ad that must be watched through: closed early, it earns nothing.</summary>
        Rewarded
    }
}

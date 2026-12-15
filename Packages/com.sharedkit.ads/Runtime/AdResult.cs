namespace Shared.Ads
{
    /// <summary>How an ad ended.</summary>
    public enum AdResult
    {
        /// <summary>The player watched what its <see cref="AdKind"/> asks.</summary>
        Watched,

        /// <summary>The player closed a rewarded ad early, or the ad was called off before it showed.</summary>
        Skipped,

        /// <summary>No ad could be shown (none to serve, none loaded in time, an SDK error). Not the player's doing.</summary>
        Unavailable
    }
}

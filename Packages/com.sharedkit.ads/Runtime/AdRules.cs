using System;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Ads
{
    /// <summary>The bargains a game strikes over an ad. None of these throws: a broken SDK reads as no ad.</summary>
    public static class AdRules
    {
        /// <summary>
        /// Whether the next use costs an ad: the first <paramref name="freeUses"/> are free, and 0 of them means
        /// none ever costs one.
        /// </summary>
        public static bool NeedsAd(int freeUses, int used)
        {
            return freeUses > 0 && used >= freeUses;
        }

        /// <summary>
        /// The ad as a toll on something the player already has: true unless they skipped it. One that can't be
        /// shown lets them through, since that isn't their doing. False once <paramref name="ct"/> is cancelled, even
        /// by the time the ad is gone.
        /// </summary>
        public static async Task<bool> PassAsync(this IAdService ads, AdKind kind, CancellationToken ct)
        {
            return await ads.TryShowAsync(kind, ct) != AdResult.Skipped && !ct.IsCancellationRequested;
        }

        /// <summary>
        /// The ad as the price of something extra: true only when it was watched. False once <paramref name="ct"/>
        /// is cancelled, even by the time the ad is gone.
        /// </summary>
        public static async Task<bool> EarnAsync(this IAdService ads, AdKind kind, CancellationToken ct)
        {
            return await ads.TryShowAsync(kind, ct) == AdResult.Watched && !ct.IsCancellationRequested;
        }

        /// <summary>Shows the ad. One called off reads as skipped, and a broken SDK as no ad.</summary>
        public static async Task<AdResult> TryShowAsync(this IAdService ads, AdKind kind, CancellationToken ct)
        {
            try
            {
                return await ads.ShowAsync(kind, ct);
            }
            catch (OperationCanceledException)
            {
                return AdResult.Skipped;
            }
            catch (Exception e)
            {
                AdLog.LogWarn($"{kind} ad failed: {e.Message}");
                return AdResult.Unavailable;
            }
        }
    }
}

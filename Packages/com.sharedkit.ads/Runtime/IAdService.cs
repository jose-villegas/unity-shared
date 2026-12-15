using System.Threading;
using System.Threading.Tasks;

namespace Shared.Ads
{
    /// <summary>
    /// Shows full-screen ads. It says how an ad ended; what that costs the player is the game's call, which
    /// <see cref="AdRules"/> makes for the two usual bargains.
    /// </summary>
    public interface IAdService
    {
        /// <summary>
        /// Shows an ad and returns once it's gone. Cancelling stops the wait for one to load; an ad already up
        /// plays to its end. Call it on Unity's main thread.
        /// </summary>
        Task<AdResult> ShowAsync(AdKind kind, CancellationToken ct);
    }
}

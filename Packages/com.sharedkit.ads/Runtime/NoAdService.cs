using System.Threading;
using System.Threading.Tasks;

namespace Shared.Ads
{
    /// <summary>
    /// Where no ad is shown (the Editor, the web, a game that plays itself): every ad counts as watched, so whatever
    /// waits on one goes straight through.
    /// </summary>
    public sealed class NoAdService : IAdService
    {
        public Task<AdResult> ShowAsync(AdKind kind, CancellationToken ct)
        {
            AdLog.LogInfo($"No ads here: {kind} counts as watched");
            return Task.FromResult(AdResult.Watched);
        }
    }
}

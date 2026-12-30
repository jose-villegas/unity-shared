using System.Threading;

namespace Shared.Baiyuandian
{
    internal sealed class SurfaceVoteRelease
    {
        private const int Active = 0;
        private const int Queued = 1;
        private const int Clearing = 2;
        private const int Abandoned = 3;
        private const int Finished = 4;
        private int state;

        internal bool CanVote => Volatile.Read(ref state) == Active;
        internal bool IsReleased => Volatile.Read(ref state) >= Abandoned;

        internal bool Queue() => Interlocked.CompareExchange(ref state, Queued, Active) == Active;
        internal bool TryClaim() => Interlocked.CompareExchange(ref state, Clearing, Queued) == Queued;
        internal bool TryAbandon() => Interlocked.CompareExchange(ref state, Abandoned, Queued) == Queued;
        internal void Complete() => Volatile.Write(ref state, Finished);
    }
}

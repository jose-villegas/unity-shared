using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>
    /// An answer still to come, for any number of callers, each of whom may stop waiting. Everyone is told directly:
    /// <c>Task.WhenAny</c> and <c>Task.WhenAll</c> would go through the thread pool, and the web has none.
    /// </summary>
    internal sealed class Pending<T>
    {
        // The game's own code must not run inside whatever finishes this.
        private const TaskCreationOptions Apart = TaskCreationOptions.RunContinuationsAsynchronously;

        private readonly TaskCompletionSource<T> answer = new(Apart);
        private readonly List<(TaskCompletionSource<T> Answer, CancellationTokenRegistration GivingUp)> callers = new();
        private bool someoneStays;

        internal Task<T> Task => answer.Task;

        /// <summary>A task for one more caller. Not to be called any more once this is being finished.</summary>
        internal Task<T> Wait(CancellationToken ct)
        {
            if (!ct.CanBeCanceled)
            {
                someoneStays = true;
                return answer.Task;
            }

            var caller = new TaskCompletionSource<T>(Apart);
            callers.Add((caller, ct.Register(() => caller.TrySetCanceled(ct))));
            return caller.Task;
        }

        /// <summary>False if every caller had stopped waiting.</summary>
        internal bool Finish(T result)
        {
            var isHeard = someoneStays;
            answer.SetResult(result);
            foreach (var caller in callers)
            {
                isHeard |= caller.Answer.TrySetResult(result);
                caller.GivingUp.Dispose();
            }

            return isHeard;
        }
    }
}

using System.Collections.Generic;
using System.Threading.Tasks;

namespace Shared.Persistence.Testing
{
    /// <summary>
    /// A server for tests: answers at once until told to answer late, refuse, go offline or lose an answer. Another
    /// device is whoever writes through <see cref="Elsewhere"/>.
    /// </summary>
    public sealed class FakeBackend : ISaveBackend
    {
        private readonly MemoryBackend stored = new();
        private readonly Queue<BackendAnswer> scripted = new();
        private TaskCompletionSource<bool> held;
        private Loss loss;

        private enum Loss
        {
            None,
            Request,
            Answer
        }

        public BackendTraits Traits => BackendTraits.None;

        /// <summary>What the server has, reached past everything this fake is told to do.</summary>
        public ISaveBackend Elsewhere => stored;

        public bool IsOffline { get; set; }

        public bool IsSignedOut { get; set; }

        /// <summary>How many writes arrived, stored or not.</summary>
        public int Writes { get; private set; }

        public void RefuseNext(string why = "refused by the test")
        {
            AnswerNext(SaveStatus.Refused, why);
        }

        /// <summary>The next write isn't stored and gets this answer. Several are given in turn.</summary>
        public void AnswerNext(SaveStatus status, string detail = null)
        {
            scripted.Enqueue(new BackendAnswer(status, detail: detail));
        }

        /// <summary>The next request waits for <see cref="Release"/>. Going offline meanwhile cuts it off.</summary>
        public void HoldNext()
        {
            held = new TaskCompletionSource<bool>();
        }

        public void Release()
        {
            var waiting = held;
            held = null;
            waiting?.SetResult(true);
        }

        /// <summary>The next write is stored, and nobody hears of it.</summary>
        public void LoseNextAnswer()
        {
            loss = Loss.Answer;
        }

        /// <summary>The next write is cut off on its way: not stored, and no answer.</summary>
        public void CutNextWrite()
        {
            loss = Loss.Request;
        }

        public async Task<BackendAnswer> ReadAsync(string name, bool older)
        {
            var problem = await ArriveAsync();
            return problem.HasValue ? new BackendAnswer(problem.Value) : await stored.ReadAsync(name, older);
        }

        public async Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
        {
            var problem = await ArriveAsync();
            if (problem.HasValue)
            {
                return new BackendAnswer(problem.Value);
            }

            Writes++;
            if (scripted.Count > 0)
            {
                return scripted.Dequeue();
            }

            var lost = loss;
            loss = Loss.None;
            if (lost == Loss.Request)
            {
                return new BackendAnswer(SaveStatus.NoAnswer);
            }

            var written = await stored.WriteAsync(name, bytes, expected);
            return lost == Loss.Answer ? new BackendAnswer(SaveStatus.NoAnswer) : written;
        }

        public async Task<BackendAnswer> DeleteAsync(string name, string expected)
        {
            var problem = await ArriveAsync();
            return problem.HasValue ? new BackendAnswer(problem.Value) : await stored.DeleteAsync(name, expected);
        }

        public async Task<SaveList> ListAsync(string prefix)
        {
            var problem = await ArriveAsync();
            return problem.HasValue ? new SaveList(problem.Value) : await stored.ListAsync(prefix);
        }

        private async Task<SaveStatus?> ArriveAsync()
        {
            if (IsOffline)
            {
                return SaveStatus.Offline;
            }

            if (held != null)
            {
                await held.Task;
                if (IsOffline)
                {
                    return SaveStatus.NoAnswer;
                }
            }

            return IsSignedOut ? SaveStatus.NotSignedIn : (SaveStatus?)null;
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Shared.Persistence.PlayTests
{
    /// <summary>
    /// With Unity's own queue for the code behind an await, which runs once a frame. The orders that can come of it are
    /// gone through in the EditMode tests.
    /// </summary>
    public sealed class LateLoadTests
    {
        [UnityTest]
        public IEnumerator AnAutosaveInEveryFrameOfALoadReplacesNothing()
        {
            var type = new SaveType<World>("world", 1);
            var stored = new MemoryBackend();
            Assert.AreEqual(SaveStatus.Done, new Saves(stored).Open(type).SaveAsync(new World { Cash = 500 }).Result.Status);
            var server = new LateServer(stored);
            var document = new Saves(server).Open(type);
            var world = new World();
            var isLoaded = false;
            var loading = LoadAsync();
            for (var frame = 0; frame < 100 && !isLoaded; frame++)
            {
                server.Answer();
                _ = document.SaveAsync(new World { Cash = world.Cash });
                yield return null;
            }

            for (var frame = 0; frame < 20; frame++)
            {
                server.Answer();
                yield return null;
            }

            Assert.IsTrue(loading.IsCompleted);
            loading.GetAwaiter().GetResult();
            Assert.AreEqual(500, world.Cash);
            Assert.IsTrue(new Saves(stored).Open(type).LoadAsync().Result.TryGetCurrent(out var now));
            Assert.AreEqual(500, now.Value.Cash);

            async Task LoadAsync()
            {
                var answer = await document.LoadAsync();
                Assert.IsTrue(answer.TryGetCurrent(out var state));
                world = state.Value;
                isLoaded = true;
            }
        }

        [Serializable]
        private sealed class World
        {
            public int Cash;
        }

        private sealed class LateServer : ISaveBackend
        {
            private readonly MemoryBackend stored;
            private readonly Queue<Action> asked = new();

            public BackendTraits Traits => BackendTraits.None;

            internal LateServer(MemoryBackend stored)
            {
                this.stored = stored;
            }

            internal void Answer()
            {
                if (asked.Count > 0)
                {
                    asked.Dequeue()();
                }
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                return Later(() => stored.ReadAsync(name, older));
            }

            public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
            {
                return Later(() => stored.WriteAsync(name, bytes, expected));
            }

            public Task<BackendAnswer> DeleteAsync(string name, string expected)
            {
                return Later(() => stored.DeleteAsync(name, expected));
            }

            public Task<SaveList> ListAsync(string prefix)
            {
                return stored.ListAsync(prefix);
            }

            private Task<BackendAnswer> Later(Func<Task<BackendAnswer>> work)
            {
                var answer = new TaskCompletionSource<BackendAnswer>();
                asked.Enqueue(() => answer.SetResult(work().Result));
                return answer.Task;
            }
        }
    }
}

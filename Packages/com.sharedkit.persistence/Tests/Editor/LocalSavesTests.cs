using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Shared.Persistence.Tests
{
    /// <summary>Over a backend on the device: what is finished when a call returns, and on which thread it ran.</summary>
    public sealed class LocalSavesTests
    {
        private static readonly SaveType<SavesTests.Purse> Type = new SaveType<SavesTests.Purse>("purse", 1);

        [Test]
        public void OverAMainThreadBackendEverythingIsDoneAtOnce()
        {
            var backend = new Slow(BackendTraits.Inline);
            var purse = new Saves(backend).Open(Type);
            Assert.IsTrue(purse.SaveAsync(new SavesTests.Purse { Cash = 1 }).IsCompleted);
            Assert.IsTrue(purse.LoadAsync().IsCompleted);
            Assert.IsTrue(purse.DeleteAsync().IsCompleted);
            Assert.AreEqual(Thread.CurrentThread.ManagedThreadId, backend.WroteOn);
        }

        [Test]
        public void ALoadIsDoneAtOnceAndASaveLeavesTheMainThread()
        {
            var backend = new Slow(BackendTraits.Inline | BackendTraits.AnyThread);
            var purse = new Saves(backend).Open(Type);
            Assert.IsTrue(purse.LoadAsync().IsCompleted);

            backend.Gate.Reset();
            var save = purse.SaveAsync(new SavesTests.Purse { Cash = 1 });
            Assert.IsFalse(save.IsCompleted);
            backend.Gate.Set();
            Assert.IsTrue(save.Wait(10000));
            Assert.AreEqual(SaveStatus.Done, save.Result.Status);
            Assert.AreNotEqual(Thread.CurrentThread.ManagedThreadId, backend.WroteOn);
        }

        // The app is paused while one save is being written and another waits.
        [Test]
        public void AFlushHasFinishedWhenItReturns()
        {
            var backend = new Slow(BackendTraits.Inline | BackendTraits.AnyThread);
            var saves = new Saves(backend);
            var purse = saves.Open(Type);
            using var cancel = new CancellationTokenSource();
            for (var i = 0; i < 50; i++)
            {
                backend.Gate.Reset();
                var first = purse.SaveAsync(new SavesTests.Purse { Cash = 2 * i });
                backend.Arrived.Wait(10000);
                var second = purse.SaveAsync(new SavesTests.Purse { Cash = 2 * i + 1 }, cancel.Token);
                Assert.IsFalse(first.IsCompleted || second.IsCompleted);
                ThreadPool.QueueUserWorkItem(_ => backend.Gate.Set());

                Assert.IsTrue(saves.FlushAsync().IsCompleted);
                Assert.IsTrue(first.IsCompleted && second.IsCompleted);
                var stored = new Saves(backend).Open(Type).LoadAsync();
                Assert.AreEqual(2 * i + 1, SavesTests.Current(stored.Result));
                backend.Arrived.Reset();
            }
        }

        private sealed class Slow : ISaveBackend
        {
            private readonly MemoryBackend stored = new();

            internal readonly ManualResetEventSlim Gate = new(true);
            internal readonly ManualResetEventSlim Arrived = new(false);
            internal volatile int WroteOn;

            public BackendTraits Traits { get; }

            internal Slow(BackendTraits traits)
            {
                Traits = traits;
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                return stored.ReadAsync(name, older);
            }

            public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
            {
                WroteOn = Thread.CurrentThread.ManagedThreadId;
                Arrived.Set();
                Gate.Wait(10000);
                return stored.WriteAsync(name, bytes, expected);
            }

            public Task<BackendAnswer> DeleteAsync(string name, string expected)
            {
                return stored.DeleteAsync(name, expected);
            }

            public Task<SaveList> ListAsync(string prefix)
            {
                return stored.ListAsync(prefix);
            }
        }
    }
}

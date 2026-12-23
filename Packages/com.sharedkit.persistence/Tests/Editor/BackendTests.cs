using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence.Testing;

namespace Shared.Persistence.Tests
{
    public sealed class MemoryBackendTests : SaveBackendContract
    {
        protected override ISaveBackend MakeEmpty()
        {
            return new MemoryBackend();
        }

        protected override ISaveBackend MakeOtherAccount(ISaveBackend backend)
        {
            return MakeEmpty();
        }

        protected override ISaveBackend Reopen(ISaveBackend backend)
        {
            return backend;
        }
    }

    public sealed class FakeBackendTests : SaveBackendContract
    {
        private FakeBackend Fake => (FakeBackend)Backend;

        protected override ISaveBackend MakeEmpty()
        {
            return new FakeBackend();
        }

        protected override ISaveBackend MakeOtherAccount(ISaveBackend backend)
        {
            return MakeEmpty();
        }

        protected override ISaveBackend Reopen(ISaveBackend backend)
        {
            return backend;
        }

        [Test]
        public async Task ARefusedWriteIsNotStoredAndTheNextIs()
        {
            var first = await Write("fleet", "first", null);
            Fake.RefuseNext("too rich");
            var refused = await Backend.WriteAsync("fleet", Bytes("second"), first);
            Assert.AreEqual(SaveStatus.Refused, refused.Status);
            Assert.AreEqual("too rich", refused.Detail);
            await AssertStored("fleet", Bytes("first"), first);
            await Write("fleet", "second", first);
        }

        [Test]
        public async Task ALostAnswerWasStoredAndACutWriteWasNot()
        {
            Fake.CutNextWrite();
            Assert.AreEqual(SaveStatus.NoAnswer, (await Backend.WriteAsync("fleet", Bytes("cut"), null)).Status);
            Assert.AreEqual(SaveStatus.Missing, (await Backend.ReadAsync("fleet", false)).Status);

            Fake.LoseNextAnswer();
            Assert.AreEqual(SaveStatus.NoAnswer, (await Backend.WriteAsync("fleet", Bytes("lost"), null)).Status);
            await AssertStored("fleet", Bytes("lost"), null);
        }

        [Test]
        public async Task GoingOfflineCutsOffWhatIsUnderWay()
        {
            Fake.HoldNext();
            var write = Backend.WriteAsync("fleet", Bytes("first"), null);
            Assert.IsFalse(write.IsCompleted);
            Fake.IsOffline = true;
            Fake.Release();
            Assert.AreEqual(SaveStatus.NoAnswer, (await write).Status);
            Assert.AreEqual(SaveStatus.Offline, (await Backend.WriteAsync("fleet", Bytes("first"), null)).Status);

            Fake.IsOffline = false;
            Fake.IsSignedOut = true;
            Assert.AreEqual(SaveStatus.NotSignedIn, (await Backend.ReadAsync("fleet", false)).Status);
            Assert.AreEqual(SaveStatus.Missing, (await Fake.Elsewhere.ReadAsync("fleet", false)).Status);
        }
    }
}

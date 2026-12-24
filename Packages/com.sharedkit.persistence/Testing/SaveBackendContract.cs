using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Shared.Persistence.Testing
{
    /// <summary>
    /// What every backend has to keep, a server too. Derive a fixture that makes one with nothing in it; the tests
    /// come along.
    /// </summary>
    public abstract class SaveBackendContract
    {
        // As ISaveBackend asks for.
        private const int LongestName = 128;

        /// <summary>The largest save the backend has to take, in bytes.</summary>
        protected virtual int LargestSave => 2 * 1024 * 1024;

        protected ISaveBackend Backend { get; private set; }

        protected abstract ISaveBackend MakeEmpty();

        /// <summary>The same store after the game was started again. One that forgets returns what it got.</summary>
        protected abstract ISaveBackend Reopen(ISaveBackend backend);

        /// <summary>
        /// The same kind of store for another player, with nothing in it. Null if there is only ever one; a server with
        /// accounts should have it checked.
        /// </summary>
        protected virtual ISaveBackend MakeOtherAccount(ISaveBackend backend)
        {
            return null;
        }

        [SetUp]
        public void SetUpBackend()
        {
            Backend = MakeEmpty();
        }

        [Test]
        public async Task NothingStoredIsMissing()
        {
            Assert.AreEqual(SaveStatus.Missing, (await Backend.ReadAsync("fleet", false)).Status);
            Assert.AreEqual(SaveStatus.Missing, (await Backend.ReadAsync("fleet", true)).Status);
            Assert.AreEqual(SaveStatus.Missing, (await Backend.DeleteAsync("fleet", "1")).Status);
            await AssertListed("");
        }

        [Test]
        public async Task WhatIsWrittenIsReadBack()
        {
            var bytes = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
            var written = await Backend.WriteAsync("fleet", bytes, null);
            Assert.AreEqual(SaveStatus.Done, written.Status, written.Detail);
            Assert.That(written.Revision, Is.Not.Null.And.Not.Empty);

            Backend = Reopen(Backend);
            await AssertStored("fleet", bytes, written.Revision);
        }

        [Test]
        public async Task EmptyAndLargestSavesFit()
        {
            var large = new byte[LargestSave];
            for (var i = 0; i < large.Length; i++)
            {
                large[i] = (byte)((i * 31) >> 3);
            }

            var empty = await Backend.WriteAsync("empty", new byte[0], null);
            Assert.AreEqual(SaveStatus.Done, empty.Status, empty.Detail);
            var full = await Backend.WriteAsync("large", large, null);
            Assert.AreEqual(SaveStatus.Done, full.Status, full.Detail);

            await AssertStored("empty", new byte[0], empty.Revision);
            var read = await Backend.ReadAsync("large", false);
            Assert.AreEqual(SaveStatus.Done, read.Status, read.Detail);
            Assert.IsTrue(large.SequenceEqual(read.Bytes));
        }

        [Test]
        public async Task AFirstWriteNeverReplaces()
        {
            var first = await Write("fleet", "first", null);
            var second = await Backend.WriteAsync("fleet", Bytes("second"), null);
            Assert.AreEqual(SaveStatus.Conflict, second.Status);
            await AssertStored("fleet", Bytes("first"), first);
        }

        [Test]
        public async Task AWriteFollowsTheRevisionItNames()
        {
            var first = await Write("fleet", "first", null);
            Backend = Reopen(Backend);
            var second = await Write("fleet", "second", first);
            Assert.AreNotEqual(first, second);

            var stale = await Backend.WriteAsync("fleet", Bytes("stale"), first);
            Assert.AreEqual(SaveStatus.Conflict, stale.Status);
            await AssertStored("fleet", Bytes("second"), second);
        }

        [Test]
        public async Task TheOlderStateIsTheOneBeforeOrNone()
        {
            var first = await Write("fleet", "first", null);
            Assert.AreEqual(SaveStatus.Missing, (await Backend.ReadAsync("fleet", true)).Status);
            var second = await Write("fleet", "second", first);
            await Write("fleet", "third", second);

            var older = await Backend.ReadAsync("fleet", true);
            if (older.Status != SaveStatus.Missing)
            {
                Assert.AreEqual(SaveStatus.Done, older.Status, older.Detail);
                Assert.AreEqual("second", Text(older.Bytes));
            }
        }

        [Test]
        public async Task ADeleteFollowsTheRevisionItNames()
        {
            var first = await Write("fleet", "first", null);
            var second = await Write("fleet", "second", first);
            Assert.AreEqual(SaveStatus.Conflict, (await Backend.DeleteAsync("fleet", first)).Status);
            Assert.AreEqual(SaveStatus.Conflict, (await Backend.DeleteAsync("fleet", null)).Status);
            await AssertStored("fleet", Bytes("second"), second);

            Assert.AreEqual(SaveStatus.Done, (await Backend.DeleteAsync("fleet", second)).Status);
            Backend = Reopen(Backend);
            await NothingStoredIsMissing();
        }

        [Test]
        public async Task ADeletedSaveIsNotWrittenOnto()
        {
            var first = await Write("fleet", "first", null);
            await Backend.DeleteAsync("fleet", first);
            Assert.AreEqual(SaveStatus.Conflict, (await Backend.WriteAsync("fleet", Bytes("late"), first)).Status);
            Assert.AreEqual(SaveStatus.Missing, (await Backend.ReadAsync("fleet", false)).Status);

            // Whoever still holds the deleted one must not take the new one for it.
            Assert.AreNotEqual(first, await Write("fleet", "again", null));
        }

        [Test]
        public async Task BytesBelongToWhoeverHoldsThem()
        {
            var bytes = Bytes("first");
            var revision = (await Backend.WriteAsync("fleet", bytes, null)).Revision;
            bytes[0] = 0;
            var read = await Backend.ReadAsync("fleet", false);
            read.Bytes[0] = 0;
            await AssertStored("fleet", Bytes("first"), revision);
        }

        [Test]
        public async Task NamesAreListedByPrefix()
        {
            foreach (var name in new[] { "fleet.kept-2", "fleet", "settings", "fleet.kept-1", "fleet_2" })
            {
                await Write(name, name, null);
            }

            var gone = await Write("fleet.kept-3", "gone", null);
            await Backend.DeleteAsync("fleet.kept-3", gone);
            Backend = Reopen(Backend);

            await AssertListed("fleet.kept-", "fleet.kept-1", "fleet.kept-2");
            await AssertListed("", "fleet", "fleet.kept-1", "fleet.kept-2", "fleet_2", "settings");
            await AssertListed("none");
            await AssertStored("fleet", Bytes("fleet"), null);
        }

        [Test]
        public async Task TheLongestNameFits()
        {
            var name = "fleet.kept-" + new string('x', LongestName - 11);
            var revision = await Write(name, "kept", null);
            Backend = Reopen(Backend);
            await AssertStored(name, Bytes("kept"), revision);
            await AssertListed("fleet.kept-", name);
            Assert.AreEqual(SaveStatus.Done, (await Backend.DeleteAsync(name, revision)).Status);
        }

        // A game that kept a revision while the player changed would write one's save over the other's.
        [Test]
        public async Task ARevisionMeansNothingInAnotherAccount()
        {
            var other = MakeOtherAccount(Backend);
            if (other == null)
            {
                Assert.Ignore("MakeOtherAccount gives none.");
            }

            var mine = await Write("fleet", "mine", null);
            var theirs = await other.WriteAsync("fleet", Bytes("theirs"), null);
            Assert.AreEqual(SaveStatus.Done, theirs.Status, theirs.Detail);
            Assert.AreEqual(SaveStatus.Conflict, (await other.WriteAsync("fleet", Bytes("late"), mine)).Status);
            Assert.AreEqual(SaveStatus.Conflict, (await other.DeleteAsync("fleet", mine)).Status);
            Assert.AreEqual("theirs", Text((await other.ReadAsync("fleet", false)).Bytes));
            await AssertStored("fleet", Bytes("mine"), mine);
        }

        [Test]
        public async Task OfManyWritersOneIsFirst()
        {
            var revision = await Write("fleet", "start", null);
            var anyThread = (Backend.Traits & BackendTraits.AnyThread) != 0;
            var writes = new List<Task<BackendAnswer>>();
            for (var i = 0; i < 8; i++)
            {
                var bytes = Bytes("writer " + i);
                writes.Add(anyThread
                    ? Task.Run(() => Backend.WriteAsync("fleet", bytes, revision))
                    : Backend.WriteAsync("fleet", bytes, revision));
            }

            var answers = await Task.WhenAll(writes);
            Assert.AreEqual(1, answers.Count(answer => answer.Status == SaveStatus.Done));
            Assert.AreEqual(7, answers.Count(answer => answer.Status == SaveStatus.Conflict));
            var winner = answers.Single(answer => answer.Status == SaveStatus.Done);
            Assert.AreEqual(winner.Revision, (await Backend.ReadAsync("fleet", false)).Revision);
        }

        [Test]
        public void AnInlineBackendIsDoneWhenItReturns()
        {
            if ((Backend.Traits & BackendTraits.Inline) == 0)
            {
                return;
            }

            Assert.IsTrue(Backend.WriteAsync("fleet", Bytes("first"), null).IsCompleted);
            Assert.IsTrue(Backend.ReadAsync("fleet", false).IsCompleted);
            Assert.IsTrue(Backend.ListAsync("").IsCompleted);
            Assert.IsTrue(Backend.DeleteAsync("fleet", "none").IsCompleted);
        }

        protected static byte[] Bytes(string text)
        {
            return Encoding.UTF8.GetBytes(text);
        }

        protected static string Text(byte[] bytes)
        {
            return Encoding.UTF8.GetString(bytes);
        }

        /// <summary>Writes, which has to succeed, and returns the new revision.</summary>
        protected async Task<string> Write(string name, string text, string expected)
        {
            var answer = await Backend.WriteAsync(name, Bytes(text), expected);
            Assert.AreEqual(SaveStatus.Done, answer.Status, answer.Detail);
            return answer.Revision;
        }

        protected async Task AssertStored(string name, byte[] bytes, string revision)
        {
            var read = await Backend.ReadAsync(name, false);
            Assert.AreEqual(SaveStatus.Done, read.Status, read.Detail);
            CollectionAssert.AreEqual(bytes, read.Bytes);
            if (revision != null)
            {
                Assert.AreEqual(revision, read.Revision);
            }
        }

        protected async Task AssertListed(string prefix, params string[] names)
        {
            var list = await Backend.ListAsync(prefix);
            Assert.AreEqual(SaveStatus.Done, list.Status, list.Detail);
            CollectionAssert.AreEqual(names, list.Names);
        }
    }
}

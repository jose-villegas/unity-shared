using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence.Testing;

namespace Shared.Persistence.Tests
{
    public sealed class SavesTests
    {
        private static readonly SaveType<Purse> Type = new SaveType<Purse>("purse", 1);

        private FakeBackend server;
        private ISaves saves;
        private ISaveDocument<Purse> purse;

        [SetUp]
        public void SetUp()
        {
            server = new FakeBackend();
            saves = new Saves(server);
            purse = saves.Open(Type);
        }

        [Test]
        public async Task WhatIsSavedIsLoadedByTheNextStart()
        {
            var missing = await purse.LoadAsync();
            Assert.AreEqual(SaveStatus.Missing, missing.Status);
            Assert.IsTrue(missing.NothingStored);
            Assert.IsFalse(missing.TryGetCurrent(out _));

            var before = DateTime.UtcNow.AddSeconds(-1);
            await Save(100);
            var loaded = await Another().LoadAsync();
            Assert.AreEqual(SaveStatus.Done, loaded.Status);
            Assert.IsTrue(loaded.TryGetCurrent(out var current));
            Assert.AreEqual(100, current.Value.Cash);
            Assert.That(current.SavedAtUtc, Is.InRange(before, DateTime.UtcNow.AddSeconds(1)));
        }

        [Test]
        public async Task EverySaveFollowsTheOneBefore()
        {
            for (var cash = 1; cash <= 5; cash++)
            {
                await Save(cash);
            }

            Assert.AreEqual(5, await Stored());
        }

        [Test]
        public async Task ASaveWithoutALoadDoesNotReplaceWhatItNeverSaw()
        {
            await Save(100);
            var answer = await Another().SaveAsync(new Purse { Cash = 1 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(100, Current(answer));
            Assert.AreEqual(100, await Stored());
        }

        [Test]
        public async Task AnotherDeviceCausesAConflictOnceSeenItCanBeOverwritten()
        {
            await Save(100);
            await SaveElsewhere(70);

            var answer = await purse.SaveAsync(new Purse { Cash = 110 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(70, Current(answer));

            // Autosaves go on while the player looks at the question.
            var meanwhile = await purse.SaveAsync(new Purse { Cash = 111 });
            Assert.AreEqual(SaveStatus.Conflict, meanwhile.Status);
            Assert.AreEqual(70, Current(meanwhile));
            Assert.AreEqual(70, await Stored());

            purse.Rebase(answer);
            await Save(112);
            Assert.AreEqual(112, await Stored());
        }

        [Test]
        public async Task ARebaseOnAnOldAnswerIsAConflictAgain()
        {
            await Save(100);
            await SaveElsewhere(70);
            var answer = await purse.SaveAsync(new Purse { Cash = 110 });
            await SaveElsewhere(60);
            purse.Rebase(answer);
            answer = await purse.SaveAsync(new Purse { Cash = 110 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(60, Current(answer));
        }

        [Test]
        public async Task TwoWhoWereToldTheSameMayBothRebase()
        {
            await Save(100);
            server.RefuseNext();
            var first = await purse.SaveAsync(new Purse { Cash = 200 });
            var second = await purse.SaveAsync(new Purse { Cash = 201 });
            purse.Rebase(first);
            await Save(90);
            purse.Rebase(second);
            await Save(91);
        }

        [Test]
        public async Task ALoadCountsAsSeen()
        {
            await Save(100);
            await SaveElsewhere(70);
            await purse.SaveAsync(new Purse { Cash = 110 });
            Assert.AreEqual(70, Current(await purse.LoadAsync()));
            await Save(75);
        }

        [Test]
        public async Task DeletedElsewhereIsAConflictWithNothing()
        {
            await Save(100);
            await Another().DeleteAsync();
            var answer = await purse.SaveAsync(new Purse { Cash = 110 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.IsTrue(answer.NothingStored);
            Assert.IsFalse(answer.TryGetCurrent(out _));
            purse.Rebase(answer);
            await Save(110);
        }

        [Test]
        public async Task ARefusalBringsWhatCountsAndHoldsLaterSaves()
        {
            await Save(100);
            server.RefuseNext("too rich");
            var answer = await purse.SaveAsync(new Purse { Cash = 1000000 });
            Assert.AreEqual(SaveStatus.Refused, answer.Status);
            Assert.AreEqual("too rich", answer.Detail);
            Assert.AreEqual(100, Current(answer));

            var writes = server.Writes;
            Assert.AreEqual(SaveStatus.Refused, (await purse.SaveAsync(new Purse { Cash = 1000001 })).Status);
            Assert.AreEqual(writes, server.Writes, "Not even sent");
            purse.Rebase(answer);
            await Save(90);
        }

        [Test]
        public async Task ARefusedFirstSaveSaysThatNothingIsStored()
        {
            server.RefuseNext();
            var answer = await purse.SaveAsync(new Purse { Cash = 1 });
            Assert.AreEqual(SaveStatus.Refused, answer.Status);
            Assert.IsTrue(answer.NothingStored);
            Assert.IsFalse(answer.TryGetCurrent(out _));
            purse.Rebase(answer);
            await Save(2);
        }

        [Test]
        public async Task WhatCountsStaysUnknownIfItCannotBeRead()
        {
            await Save(100);
            await SaveElsewhere(70);
            var flaky = new Flaky(server) { FailReads = true };
            var document = new Saves(flaky).Open(Type);
            document.Rebase(new Saved<Purse>(new Purse(), "an old revision"));

            var answer = await document.SaveAsync(new Purse { Cash = 1 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.IsFalse(answer.TryGetCurrent(out _));
            Assert.IsFalse(answer.NothingStored, "Unknown is not nothing");

            flaky.FailReads = false;
            document.Rebase(answer);
            answer = await document.SaveAsync(new Purse { Cash = 1 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(70, Current(answer));
        }

        [Test]
        public async Task OfManySavesTheLastWinsAndNoneIsPiledUp()
        {
            server.HoldNext();
            var tasks = Enumerable.Range(1, 20).Select(cash => purse.SaveAsync(new Purse { Cash = cash })).ToArray();
            Assert.IsFalse(tasks.Any(task => task.IsCompleted));
            server.Release();
            var answers = await Task.WhenAll(tasks);

            Assert.IsTrue(answers.All(answer => answer.Status == SaveStatus.Done));
            Assert.AreEqual(1, Current(answers[0]));
            Assert.IsTrue(answers.Skip(1).All(answer => Current(answer) == 20), "The one that ran answers for all");
            Assert.AreEqual(2, server.Writes);
            Assert.AreEqual(20, await Stored());
        }

        [Test]
        public async Task ASaveThatWaitedBehindARefusalIsNotSent()
        {
            await Save(100);
            server.HoldNext();
            server.RefuseNext();
            var refused = purse.SaveAsync(new Purse { Cash = 200 });
            var waiting = purse.SaveAsync(new Purse { Cash = 201 });
            server.Release();
            Assert.AreEqual(SaveStatus.Refused, (await refused).Status);
            Assert.AreEqual(SaveStatus.Refused, (await waiting).Status);
            Assert.AreEqual(2, server.Writes);
            Assert.AreEqual(100, await Stored());
        }

        [Test]
        public async Task RequestsKeepTheirOrder()
        {
            server.HoldNext();
            var first = purse.SaveAsync(new Purse { Cash = 1 });
            var loaded = purse.LoadAsync();
            var second = purse.SaveAsync(new Purse { Cash = 2 });
            server.Release();
            Assert.AreEqual(1, Current(await loaded));
            Assert.AreEqual(SaveStatus.Done, (await first).Status);
            Assert.AreEqual(SaveStatus.Done, (await second).Status);
            Assert.AreEqual(2, await Stored());
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task AfterALostAnswerTheNextSaveGoesOn(bool arrived)
        {
            await Save(100);
            if (arrived)
            {
                server.LoseNextAnswer();
            }
            else
            {
                server.CutNextWrite();
            }

            Assert.AreEqual(SaveStatus.NoAnswer, (await purse.SaveAsync(new Purse { Cash = 101 })).Status);
            Assert.AreEqual(arrived ? 101 : 100, await Stored());
            await Save(102);
            Assert.AreEqual(102, await Stored());
        }

        // A disk that takes everything and then reports an error.
        [Test]
        public async Task AFailedSaveThatIsStoredAnywayIsNotSomeoneElses()
        {
            var flaky = new Flaky(server) { FailAfterWrite = true };
            var document = new Saves(flaky).Open(Type);
            Assert.AreEqual(SaveStatus.Failed, (await document.SaveAsync(new Purse { Cash = 1 })).Status);
            Assert.AreEqual(1, await Stored());
            flaky.FailAfterWrite = false;
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new Purse { Cash = 2 })).Status);
            Assert.AreEqual(2, await Stored());
        }

        [Test]
        public async Task SeveralLostAnswersInARowAreRecognised()
        {
            await Save(100);
            server.LoseNextAnswer();
            await purse.SaveAsync(new Purse { Cash = 101 });
            for (var cash = 102; cash < 105; cash++)
            {
                server.AnswerNext(SaveStatus.NoAnswer);
                await purse.SaveAsync(new Purse { Cash = cash });
            }

            await Save(105);
            Assert.AreEqual(105, await Stored());
        }

        [Test]
        public async Task SomeoneElseAfterALostAnswerIsStillAConflict()
        {
            await Save(100);
            server.LoseNextAnswer();
            await purse.SaveAsync(new Purse { Cash = 101 });
            await SaveElsewhere(50);
            var answer = await purse.SaveAsync(new Purse { Cash = 102 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(50, Current(answer));
        }

        [Test]
        public async Task ALostSaveThatArrivesAfterALoadIsAConflict()
        {
            await Save(100);
            var late = new Late(server);
            var document = new Saves(late).Open(Type);
            await document.LoadAsync();
            late.KeepNext = true;
            Assert.AreEqual(SaveStatus.NoAnswer, (await document.SaveAsync(new Purse { Cash = 40 })).Status);

            // The game asked, saw 100 and went on from there: the purchase of 60 it gave up on must not slip through.
            Assert.AreEqual(100, Current(await document.LoadAsync()));
            await late.DeliverAsync();
            var answer = await document.SaveAsync(new Purse { Cash = 101 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(40, Current(answer));
        }

        [Test]
        public async Task OfflineChangesNothingAndNothingIsSentLater()
        {
            await Save(100);
            server.IsOffline = true;
            Assert.AreEqual(SaveStatus.Offline, (await purse.SaveAsync(new Purse { Cash = 101 })).Status);
            var loaded = await purse.LoadAsync();
            Assert.AreEqual(SaveStatus.Offline, loaded.Status);
            Assert.IsFalse(loaded.NothingStored);
            server.IsOffline = false;
            server.IsSignedOut = true;
            Assert.AreEqual(SaveStatus.NotSignedIn, (await purse.SaveAsync(new Purse { Cash = 102 })).Status);
            server.IsSignedOut = false;
            Assert.AreEqual(1, server.Writes);
            Assert.AreEqual(100, await Stored());
            await Save(103);
        }

        [Test]
        public async Task DeletingWorksWithOrWithoutALoad()
        {
            await Save(100);
            Assert.AreEqual(SaveStatus.Done, (await purse.DeleteAsync()).Status);
            Assert.AreEqual(SaveStatus.Missing, (await purse.DeleteAsync()).Status);
            await Save(1);
            Assert.AreEqual(SaveStatus.Done, (await Another().DeleteAsync()).Status);
            Assert.AreEqual(SaveStatus.Missing, (await purse.LoadAsync()).Status);
        }

        [Test]
        public async Task DeletingWhatSomeoneElseChangedIsAConflict()
        {
            await Save(100);
            await SaveElsewhere(70);
            var answer = await purse.DeleteAsync();
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(70, Current(answer));
            Assert.AreEqual(SaveStatus.Conflict, (await purse.DeleteAsync()).Status, "Not seen yet");
            purse.Rebase(answer);
            Assert.AreEqual(SaveStatus.Done, (await purse.DeleteAsync()).Status);
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task ALoadNobodyWaitedForCountsAsNotSeen(bool saveMeanwhile)
        {
            await LoadedThenChangedElsewhere();
            using var limit = new CancellationTokenSource();
            server.HoldNext();
            var load = purse.LoadAsync(limit.Token);
            var save = saveMeanwhile ? purse.SaveAsync(new Purse { Cash = 5 }) : null;
            limit.Cancel();
            await AssertCancelled(load);
            server.Release();
            var answer = await (save ?? purse.SaveAsync(new Purse { Cash = 5 }));
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(2, await Stored());
            purse.Rebase(answer);
            Assert.AreEqual(SaveStatus.Done, (await purse.SaveAsync(new Purse { Cash = 5 })).Status);
        }

        [Test]
        public async Task ASaveAskedForDuringALoadHasNotSeenWhatItBrings()
        {
            await LoadedThenChangedElsewhere();
            server.HoldNext();
            var load = purse.LoadAsync();
            var save = purse.SaveAsync(new Purse { Cash = 5 });
            server.Release();
            Assert.AreEqual(2, Current(await load));
            var answer = await save;
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(2, Current(answer));
            Assert.AreEqual(SaveStatus.Conflict, (await purse.SaveAsync(new Purse { Cash = 3 })).Status, "Newer than the load");
            purse.Rebase(answer);
            Assert.AreEqual(SaveStatus.Done, (await purse.SaveAsync(new Purse { Cash = 3 })).Status);
        }

        // What is stored is as known, but the save is one the game made before it could take the refused one back.
        [Test]
        public async Task ASaveAskedForDuringALoadAfterARefusalIsNotSent()
        {
            await purse.SaveAsync(new Purse { Cash = 1 });
            server.RefuseNext();
            Assert.AreEqual(SaveStatus.Refused, (await purse.SaveAsync(new Purse { Cash = 5 })).Status);
            server.HoldNext();
            var load = purse.LoadAsync();
            var save = purse.SaveAsync(new Purse { Cash = 6 });
            server.Release();
            Assert.AreEqual(1, Current(await load));
            Assert.AreEqual(SaveStatus.Refused, (await save).Status);
            Assert.AreEqual(1, await Stored());
        }

        [Test]
        public async Task ALoadThatBringsNothingNewIsInNoSavesWay()
        {
            await purse.SaveAsync(new Purse { Cash = 1 });
            server.HoldNext();
            var load = purse.LoadAsync();
            var save = purse.SaveAsync(new Purse { Cash = 5 });
            server.Release();
            Assert.AreEqual(1, Current(await load));
            Assert.AreEqual(SaveStatus.Done, (await save).Status);

            server.LoseNextAnswer();
            Assert.AreEqual(SaveStatus.NoAnswer, (await purse.SaveAsync(new Purse { Cash = 6 })).Status);
            server.HoldNext();
            load = purse.LoadAsync();
            save = purse.SaveAsync(new Purse { Cash = 7 });
            server.Release();
            Assert.AreEqual(6, Current(await load), "The game's own");
            Assert.AreEqual(SaveStatus.Done, (await save).Status);
        }

        private async Task LoadedThenChangedElsewhere()
        {
            await purse.SaveAsync(new Purse { Cash = 1 });
            var elsewhere = Another();
            await elsewhere.LoadAsync();
            await elsewhere.SaveAsync(new Purse { Cash = 2 });
        }

        [Test]
        public async Task CancellingEndsTheWaitNotTheSave()
        {
            using var cancel = new CancellationTokenSource();
            server.HoldNext();
            var save = purse.SaveAsync(new Purse { Cash = 5 }, cancel.Token);
            cancel.Cancel();
            await AssertCancelled(save);
            server.Release();
            await saves.FlushAsync();
            Assert.AreEqual(5, await Stored());

            var never = purse.SaveAsync(new Purse { Cash = 6 }, cancel.Token);
            await AssertCancelled(never);
            await saves.FlushAsync();
            Assert.AreEqual(5, await Stored(), "Cancelled before it was asked for");
        }

        [Test]
        public async Task ASaveThatThrowsIsNotCarriedOutLater()
        {
            var cancel = new CancellationTokenSource();
            var gone = cancel.Token;
            cancel.Dispose();
            server.HoldNext();
            var first = purse.SaveAsync(new Purse { Cash = 1 });
            var threw = Throws(2);
            var waiting = purse.SaveAsync(new Purse { Cash = 3 });
            Assert.AreEqual(threw, Throws(4));
            server.Release();
            await first;

            // Not every runtime minds the token.
            Assert.AreEqual(threw ? 3 : 4, Current(await waiting));
            Assert.AreEqual(2, server.Writes);

            bool Throws(int cash)
            {
                try
                {
                    _ = purse.SaveAsync(new Purse { Cash = cash }, gone);
                    return false;
                }
                catch (ObjectDisposedException)
                {
                    return true;
                }
            }
        }

        [Test]
        public async Task FlushingWaitsForEveryDocument()
        {
            var other = saves.Open(Type.Named("other"));
            server.HoldNext();
            _ = purse.SaveAsync(new Purse { Cash = 1 });
            _ = purse.SaveAsync(new Purse { Cash = 2 });
            _ = other.SaveAsync(new Purse { Cash = 3 });
            var flush = saves.FlushAsync();
            Assert.IsFalse(flush.IsCompleted);
            server.Release();
            await flush;
            Assert.AreEqual(2, await Stored());
            CollectionAssert.AreEqual(new[] { "other", "purse" }, (await saves.ListAsync("")).Names);
        }

        [Test]
        public async Task AFlushDoesNotWaitForARebase()
        {
            await Save(1);
            server.RefuseNext();
            purse.Rebase(await purse.SaveAsync(new Purse { Cash = 2 }));
            Assert.IsTrue(saves.FlushAsync().IsCompleted, "It is carried out with the next request");
            await Save(3);
        }

        // The web has no thread pool: whatever waits has to go on by the main thread's own queue.
        [Test]
        public void WaitingNeedsNoOtherThread()
        {
            var before = SynchronizationContext.Current;
            var mainThread = new OneThread();
            SynchronizationContext.SetSynchronizationContext(mainThread);
            try
            {
                using var cancel = new CancellationTokenSource();
                server.HoldNext();
                var save = purse.SaveAsync(new Purse { Cash = 5 }, cancel.Token);
                var given = purse.LoadAsync(cancel.Token);
                var kept = purse.LoadAsync();
                var flush = saves.FlushAsync();
                var after = GoOnAfter(save);
                mainThread.RunAll();
                Assert.IsFalse(save.IsCompleted || flush.IsCompleted);

                server.Release();
                mainThread.RunAll();
                Assert.IsTrue(save.IsCompleted && given.IsCompleted && kept.IsCompleted, "Answers");
                Assert.IsTrue(flush.IsCompleted, "Flush");
                Assert.IsTrue(after.IsCompleted, "The game's own code");

                server.HoldNext();
                var list = saves.ListAsync("", cancel.Token);
                var load = purse.LoadAsync(cancel.Token);
                var other = purse.LoadAsync();
                cancel.Cancel();
                mainThread.RunAll();
                Assert.IsTrue(list.IsCanceled && load.IsCanceled);
                server.Release();
                mainThread.RunAll();
                Assert.AreEqual(5, Current(other.Result), "One caller giving up is nothing to the other");
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(before);
            }
        }

        [Test]
        public async Task ABackendThatThrowsIsAnAnswer()
        {
            var flaky = new Flaky(server) { Throw = true };
            var document = new Saves(flaky).Open(Type);
            var loaded = await document.LoadAsync();
            Assert.AreEqual(SaveStatus.Failed, loaded.Status);
            Assert.That(loaded.Detail, Does.Contain("broken"));
            Assert.AreEqual(SaveStatus.NoAnswer, (await document.SaveAsync(new Purse())).Status, "It may have arrived");
            Assert.AreEqual(SaveStatus.Failed, (await new Saves(flaky).ListAsync("")).Status);
            flaky.Throw = false;
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new Purse { Cash = 3 })).Status);
        }

        [Test]
        public async Task AStateFromTheServersOwnCommandIsFollowed()
        {
            await Save(100);
            await SaveElsewhere(40);
            var bought = await server.Elsewhere.ReadAsync("purse", false);
            purse.Rebase(new Saved<Purse>(new Purse { Cash = 40 }, bought.Revision));
            await Save(45);
        }

        [Test]
        public void MisuseThrows()
        {
            Assert.That(() => new Saves(null), Throws.ArgumentNullException);
            foreach (var name in new[] { null, "", "my json", "json\n", "j\u00e4son", new string('j', 33) })
            {
                Assert.That(() => new Saves(server, new NamedFormat(name)), Throws.ArgumentException, name);
            }

            Assert.That(() => saves.Open<Purse>(null), Throws.ArgumentNullException);
            Assert.That(() => { purse.SaveAsync(null); }, Throws.ArgumentNullException);
            Assert.That(() => purse.Rebase((SaveAnswer<Purse>)null), Throws.ArgumentNullException);
            Assert.That(() => purse.Rebase((Saved<Purse>)null), Throws.ArgumentNullException);
            Assert.AreSame(purse, saves.Open(Type), "Two would not know of each other's saves");
            Assert.That(() => saves.Open(new SaveType<Purse>("purse", 2)), Throws.InvalidOperationException);
            Assert.That(() => saves.Open(new SaveType<string>("purse", 1)), Throws.InvalidOperationException);
            foreach (var name in new[] { null, "", "Fleet", "a b", "../a", "a/b", ".a", "a.", "\u00e4", new string('a', 101) })
            {
                Assert.That(() => new SaveType<Purse>(name, 1), Throws.ArgumentException, name);
            }
        }

        internal static int Current(SaveAnswer<Purse> answer)
        {
            Assert.IsTrue(answer.TryGetCurrent(out var current), $"{answer.Status}: {answer.Detail}");
            return current.Value.Cash;
        }

        private static async Task GoOnAfter(Task task)
        {
            await task;
        }

        private static async Task AssertCancelled(Task task)
        {
            try
            {
                await task;
            }
            catch (OperationCanceledException)
            {
                return;
            }

            Assert.Fail("Not cancelled");
        }

        private async Task Save(int cash)
        {
            var answer = await purse.SaveAsync(new Purse { Cash = cash });
            Assert.AreEqual(SaveStatus.Done, answer.Status, answer.Detail);
            Assert.AreEqual(cash, Current(answer));
        }

        private ISaveDocument<Purse> Another()
        {
            return new Saves(server.Elsewhere).Open(Type);
        }

        private async Task SaveElsewhere(int cash)
        {
            var document = Another();
            await document.LoadAsync();
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new Purse { Cash = cash })).Status);
        }

        private async Task<int> Stored()
        {
            return Current(await Another().LoadAsync());
        }

        [Serializable]
        internal sealed class Purse
        {
            public int Cash;
        }

        private sealed class OneThread : SynchronizationContext
        {
            private readonly ConcurrentQueue<Action> waiting = new();

            public override void Post(SendOrPostCallback call, object state)
            {
                waiting.Enqueue(() => call(state));
            }

            internal void RunAll()
            {
                while (waiting.TryDequeue(out var next))
                {
                    next();
                }
            }
        }

        private sealed class NamedFormat : ISaveFormat
        {
            public string Name { get; }

            internal NamedFormat(string name)
            {
                Name = name;
            }

            public byte[] Write<T>(T value) where T : class
            {
                return new byte[0];
            }

            public T Read<T>(byte[] bytes) where T : class
            {
                return null;
            }
        }

        private sealed class Flaky : ISaveBackend
        {
            private readonly ISaveBackend real;

            internal bool FailReads;
            internal bool FailAfterWrite;
            internal bool Throw;

            public BackendTraits Traits => real.Traits;

            internal Flaky(ISaveBackend real)
            {
                this.real = real;
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                Break();
                return FailReads ? Task.FromResult(new BackendAnswer(SaveStatus.Offline)) : real.ReadAsync(name, older);
            }

            public async Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
            {
                Break();
                var answer = await real.WriteAsync(name, bytes, expected);
                return FailAfterWrite ? new BackendAnswer(SaveStatus.Failed) : answer;
            }

            public Task<BackendAnswer> DeleteAsync(string name, string expected)
            {
                Break();
                return real.DeleteAsync(name, expected);
            }

            public Task<SaveList> ListAsync(string prefix)
            {
                Break();
                return real.ListAsync(prefix);
            }

            private void Break()
            {
                if (Throw)
                {
                    throw new InvalidOperationException("broken");
                }
            }
        }

        // A server that takes a write long after everybody stopped waiting for it.
        private sealed class Late : ISaveBackend
        {
            private readonly ISaveBackend real;
            private Func<Task> kept;

            internal bool KeepNext;

            public BackendTraits Traits => real.Traits;

            internal Late(ISaveBackend real)
            {
                this.real = real;
            }

            internal Task DeliverAsync()
            {
                return kept();
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                return real.ReadAsync(name, older);
            }

            public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
            {
                if (!KeepNext)
                {
                    return real.WriteAsync(name, bytes, expected);
                }

                KeepNext = false;
                kept = () => real.WriteAsync(name, bytes, expected);
                return Task.FromResult(new BackendAnswer(SaveStatus.NoAnswer));
            }

            public Task<BackendAnswer> DeleteAsync(string name, string expected)
            {
                return real.DeleteAsync(name, expected);
            }

            public Task<SaveList> ListAsync(string prefix)
            {
                return real.ListAsync(prefix);
            }
        }
    }
}

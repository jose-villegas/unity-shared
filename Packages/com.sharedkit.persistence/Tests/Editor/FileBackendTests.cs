using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence.Testing;

namespace Shared.Persistence.Tests
{
    public sealed class FileBackendTests : SaveBackendContract
    {
        private static readonly SaveType<SavesTests.Purse> Type = new SaveType<SavesTests.Purse>("fleet", 1);

        private string folder;

        // The first save goes to a, the second to b.
        private string FirstCopy => Path.Combine(folder, "save.fleet.a");

        private string SecondCopy => Path.Combine(folder, "save.fleet.b");

        protected override ISaveBackend MakeEmpty()
        {
            folder = Path.Combine(Path.GetTempPath(), "persistence-" + Guid.NewGuid().ToString("N"));
            return new FileBackend(folder);
        }

        protected override ISaveBackend Reopen(ISaveBackend backend)
        {
            return new FileBackend(folder);
        }

        protected override ISaveBackend MakeOtherAccount(ISaveBackend backend)
        {
            return new FileBackend(Path.Combine(folder, "other"));
        }

        [TearDown]
        public void RemoveFolder()
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        // The first line is written last, and is zeros until the rest is on the disk.
        [Test]
        public async Task AWriteCutAnywhereLeavesTheOneBefore()
        {
            var first = await Write("fleet", "first", null);
            await Write("fleet", "second", first);
            foreach (var cut in CutsOf(File.ReadAllBytes(SecondCopy)))
            {
                File.WriteAllBytes(SecondCopy, cut);
                await AssertStored("fleet", Bytes("first"), first);
                await AssertGoesOn(first);
            }
        }

        [Test]
        public async Task AFirstWriteCutAnywhereIsMissing()
        {
            await Write("fleet", "first", null);
            foreach (var cut in CutsOf(File.ReadAllBytes(FirstCopy)))
            {
                File.WriteAllBytes(FirstCopy, cut);
                Assert.AreEqual(SaveStatus.Missing, (await Backend.ReadAsync("fleet", false)).Status);
                await AssertListed("");
                await Write("fleet", "again", null);
                File.Delete(FirstCopy);
            }
        }

        [Test]
        public async Task AWriteThatFailsLeavesNoFileBehind()
        {
            var full = new FileBackend(folder) { BeforeFinishing = () => throw new IOException("full") };
            Assert.AreEqual(SaveStatus.Failed, (await full.WriteAsync("fleet", Bytes("first"), null)).Status);
            CollectionAssert.IsEmpty(Directory.GetFiles(folder, "save.*"));

            var first = await Write("fleet", "first", null);
            var second = await Write("fleet", "second", first);
            Assert.AreEqual(SaveStatus.Failed, (await full.WriteAsync("fleet", Bytes("third"), second)).Status);
            CollectionAssert.AreEqual(new[] { SecondCopy }, Directory.GetFiles(folder, "save.*"));
            await AssertStored("fleet", Bytes("second"), second);
            await Write("fleet", "third", second);
        }

        [Test]
        public async Task DeletingClearsAWriteThatWasCutOff()
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(FirstCopy, new byte[200]);
            Assert.AreEqual(SaveStatus.Missing, (await new Saves(Backend).Open(Type).DeleteAsync()).Status);
            CollectionAssert.IsEmpty(Directory.GetFiles(folder, "save.*"));
        }

        // It was answered with Done, so going back to the one before must not pass for the newest.
        [Test]
        public async Task AFinishedSaveThatIsDamagedOrShortenedIsUnreadable()
        {
            var first = await Write("fleet", "first", null);
            await Write("fleet", "second", first);
            var whole = File.ReadAllBytes(SecondCopy);
            for (var at = 0; at < whole.Length; at++)
            {
                var damaged = (byte[])whole.Clone();
                damaged[at] ^= 0x15;
                await AssertKept(damaged);
                if (at > 0)
                {
                    await AssertKept(whole.Take(at).ToArray());
                }
            }

            await AssertKept(whole.Append((byte)0).ToArray());
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task SettingAsideLosesNeitherFile(bool newerIsDamaged)
        {
            var saves = new Saves(Backend);
            var document = saves.Open(Type);
            await document.SaveAsync(new SavesTests.Purse { Cash = 1 });
            await document.SaveAsync(new SavesTests.Purse { Cash = 2 });
            await saves.FlushAsync();
            var path = newerIsDamaged ? SecondCopy : FirstCopy;
            var damaged = File.ReadAllBytes(path);
            damaged[7] ^= 1;
            File.WriteAllBytes(path, damaged);

            document = new Saves(Reopen(Backend)).Open(Type);
            var good = newerIsDamaged ? 1 : 2;
            Assert.AreEqual(good, SavesTests.Current(await document.LoadAsync()));
            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);

            // Gone before it could save again.
            var next = new Saves(Reopen(Backend));
            Assert.AreEqual(SaveStatus.Missing, (await next.Open(Type).LoadAsync()).Status);
            Assert.AreEqual(good, SavesTests.Current(await next.Open(Type.Named(aside.Detail + "-older")).LoadAsync()));
            CollectionAssert.AreEqual(damaged, (await Backend.ReadAsync(aside.Detail, false)).Bytes);
        }

        [Test]
        public async Task SettingAsideKeepsTwoDamagedFiles()
        {
            var first = await Write("fleet", "first", null);
            await Write("fleet", "second", first);
            var one = File.ReadAllBytes(FirstCopy);
            var two = File.ReadAllBytes(SecondCopy);
            one[one.Length - 1] ^= 1;
            two[two.Length - 1] ^= 1;
            File.WriteAllBytes(FirstCopy, one);
            File.WriteAllBytes(SecondCopy, two);

            var aside = await new Saves(Backend).Open(Type).SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
            CollectionAssert.AreEqual(two, (await Backend.ReadAsync(aside.Detail, false)).Bytes);
            CollectionAssert.AreEqual(one, (await Backend.ReadAsync(aside.Detail + "-older", false)).Bytes);
        }

        [Test]
        public async Task ADamagedSaveIsSetAsideAndTheOneBeforeOffered()
        {
            var saves = new Saves(Backend);
            var document = saves.Open(Type);
            await document.SaveAsync(new SavesTests.Purse { Cash = 1 });
            await document.SaveAsync(new SavesTests.Purse { Cash = 2 });
            await saves.FlushAsync();
            var damaged = File.ReadAllBytes(SecondCopy);
            damaged[damaged.Length - 2] ^= 1;
            File.WriteAllBytes(SecondCopy, damaged);

            document = new Saves(Reopen(Backend)).Open(Type);
            var loaded = await document.LoadAsync();
            Assert.AreEqual(SaveStatus.Unreadable, loaded.Status);
            Assert.AreEqual(1, SavesTests.Current(loaded));
            Assert.AreEqual(SaveStatus.Unreadable, (await document.SaveAsync(new SavesTests.Purse())).Status);

            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            CollectionAssert.AreEqual(damaged, (await Backend.ReadAsync(aside.Detail, false)).Bytes);
        }

        // The file is damaged, or it is whole and holds something the game can't read. The disk is full, or the app is gone
        // with the write half done.
        [Test]
        public async Task ReplacingWhatWasGivenUpNeverLosesTheStateBefore([Values] bool file, [Values] bool gone)
        {
            var saves = new Saves(Backend);
            await saves.Open(Type).SaveAsync(new SavesTests.Purse { Cash = 1 });
            var second = await Write("fleet", "not a save", (await Backend.ReadAsync("fleet", false)).Revision);
            Assert.IsNotNull(second);
            if (file)
            {
                var damaged = File.ReadAllBytes(SecondCopy);
                damaged[7] ^= 1;
                File.WriteAllBytes(SecondCopy, damaged);
            }

            var disk = new FileBackend(folder) { BeforeFinishing = () => throw new IOException("full") };
            var document = new Saves(disk).Open(Type);
            var loaded = await document.LoadAsync();
            Assert.AreEqual((SaveStatus.Unreadable, 1), (loaded.Status, SavesTests.Current(loaded)));
            document.GiveUp(loaded);
            Assert.AreEqual(SaveStatus.Failed, (await document.SaveAsync(new SavesTests.Purse { Cash = 2 })).Status);
            if (gone)
            {
                File.WriteAllBytes(SecondCopy, new byte[200]);
            }

            var next = await new Saves(Reopen(Backend)).Open(Type).LoadAsync();
            Assert.AreEqual((SaveStatus.Done, 1), (next.Status, SavesTests.Current(next)));

            // The game that goes on saves as if nothing had been.
            disk.BeforeFinishing = null;
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 3 })).Status);
            Assert.AreEqual(3, SavesTests.Current(await new Saves(Reopen(Backend)).Open(Type).LoadAsync()));
        }

        [Test]
        public async Task TheOnlyFileStaysUntilTheSaveInItsPlaceIsStored()
        {
            await Write("fleet", "first", null);
            File.WriteAllText(FirstCopy, "damaged");
            var disk = new FileBackend(folder) { BeforeFinishing = () => throw new IOException("full") };
            var document = new Saves(disk).Open(Type);
            document.GiveUp(await document.LoadAsync());
            Assert.AreEqual(SaveStatus.Failed, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            Assert.AreEqual("damaged", File.ReadAllText(FirstCopy));
            disk.BeforeFinishing = null;
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 2 })).Status);
            Assert.AreEqual(2, SavesTests.Current(await new Saves(Reopen(Backend)).Open(Type).LoadAsync()));
        }

        [Test]
        public async Task ADamagedSaveAfterOneOfANewerVersionCountsAsNewer()
        {
            await Write("fleet", "not a save", await Write("fleet", "save 1 json 9 id 0\n{}", null));
            var files = new[] { File.ReadAllBytes(FirstCopy), File.ReadAllBytes(SecondCopy) };
            var document = new Saves(Backend).Open(Type);
            Assert.AreEqual(SaveStatus.NewerVersion, (await document.LoadAsync()).Status);
            Assert.AreEqual(SaveStatus.NewerVersion, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            CollectionAssert.AreEqual(files, new[] { File.ReadAllBytes(FirstCopy), File.ReadAllBytes(SecondCopy) });
        }

        // The state before it is whole, but the game can't read that one either.
        [Test]
        public async Task AFullDiskDoesNotBringBackWhatWasGivenUp([Values("damaged", "copy 2 of a later package")] string given)
        {
            await Write("fleet", "second", await Write("fleet", "not a save", null));
            File.WriteAllText(SecondCopy, given);
            var disk = new FileBackend(folder) { BeforeFinishing = () => throw new IOException("full") };
            var document = new Saves(disk).Open(Type);
            document.GiveUp(await document.LoadAsync());
            Assert.AreEqual(SaveStatus.Failed, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            disk.BeforeFinishing = null;
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 2 })).Status);
            Assert.AreEqual(2, SavesTests.Current(await new Saves(Reopen(Backend)).Open(Type).LoadAsync()));
        }

        // The app is gone when the new save is stored and the file it replaces is still there. That one stays what is stored,
        // and a damaged one offers the new save as the state before it.
        [Test]
        public async Task GoneBeforeWhatWasGivenUpIsDeletedTheNextSaveStillWorks(
            [Values("damaged", "copy 2 of a later package")] string given)
        {
            await Write("fleet", "first", null);
            File.WriteAllText(FirstCopy, given);
            var document = new Saves(Backend).Open(Type);
            document.GiveUp(await document.LoadAsync());
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            Assert.IsFalse(File.Exists(FirstCopy));
            File.WriteAllText(FirstCopy, given);

            document = new Saves(Reopen(Backend)).Open(Type);
            var loaded = await document.LoadAsync();
            var isDamaged = given == "damaged";
            Assert.AreEqual(isDamaged ? SaveStatus.Unreadable : SaveStatus.NewerVersion, loaded.Status);
            Assert.AreEqual(isDamaged, loaded.TryGetCurrent(out var offered));
            Assert.AreEqual(isDamaged ? 1 : (int?)null, offered?.Value.Cash);
            document.GiveUp(loaded);
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 2 })).Status);
            Assert.AreEqual(2, SavesTests.Current(await new Saves(Reopen(Backend)).Open(Type).LoadAsync()));
        }

        // Nobody knows which of them was the later one, and a new save has to count more than either.
        [Test]
        public async Task TwoDamagedFilesAreReplacedByOneSave()
        {
            var first = await Write("fleet", "first", null);
            await Write("fleet", "second", first);
            foreach (var path in new[] { FirstCopy, SecondCopy })
            {
                File.WriteAllText(path, "damaged");
            }

            var document = new Saves(Backend).Open(Type);
            document.GiveUp(await document.LoadAsync());
            for (var cash = 1; cash < 4; cash++)
            {
                Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = cash })).Status);
                Assert.AreEqual(cash, SavesTests.Current(await new Saves(Reopen(Backend)).Open(Type).LoadAsync()));
            }
        }

        [Test]
        public async Task ALockedFileIsNotMissing()
        {
            var first = await Write("fleet", "first", null);
            using (new FileStream(FirstCopy, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.AreEqual(SaveStatus.Failed, (await Backend.ReadAsync("fleet", false)).Status);
                Assert.AreEqual(SaveStatus.Failed, (await Backend.WriteAsync("fleet", Bytes("new"), null)).Status);
                Assert.AreEqual(SaveStatus.Failed, (await Backend.DeleteAsync("fleet", first)).Status);
                Assert.AreEqual(SaveStatus.Failed, (await Backend.ListAsync("")).Status);
            }

            await AssertStored("fleet", Bytes("first"), first);
        }

        // As a virus scanner does.
        [Test]
        public async Task AFileHeldForAMomentIsWaitedFor()
        {
            var first = await Write("fleet", "first", null);
            var held = new FileStream(FirstCopy, FileMode.Open, FileAccess.Read, FileShare.None);
            var release = Task.Run(() =>
            {
                Thread.Sleep(100);
                held.Dispose();
            });
            await AssertStored("fleet", Bytes("first"), first);
            await release;
        }

        [Test]
        public async Task AnotherCopyOfTheGameThatIsWritingIsWaitedForAWhile()
        {
            var first = await Write("fleet", "first", null);
            using (new FileStream(Path.Combine(folder, "lock"), FileMode.Open, FileAccess.Write, FileShare.None))
            {
                Assert.AreEqual(SaveStatus.Failed, (await Backend.WriteAsync("fleet", Bytes("new"), first)).Status);
            }

            await Write("fleet", "second", first);
        }

        // One may wait for the lock too long and is told Failed. Nothing else may go wrong, and no write may get lost.
        [Test]
        public async Task CopiesOfTheGameWritingAtOnceLoseNothing()
        {
            await Write("count", "0", null);
            var failures = new ConcurrentQueue<string>();
            var end = DateTime.UtcNow.AddSeconds(60);
            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
            {
                var own = Reopen(Backend);
                for (var done = 0; done < 25 && DateTime.UtcNow < end;)
                {
                    var answer = await own.ReadAsync("count", false);
                    if (answer.Status == SaveStatus.Done)
                    {
                        var next = Bytes((int.Parse(Text(answer.Bytes)) + 1).ToString());
                        answer = await own.WriteAsync("count", next, answer.Revision);
                        done += answer.Status == SaveStatus.Done ? 1 : 0;
                    }

                    if (answer.Status != SaveStatus.Done && answer.Status != SaveStatus.Conflict)
                    {
                        failures.Enqueue($"{answer.Status}: {answer.Detail}");
                    }
                }
            })));

            TestContext.WriteLine($"{failures.Count} failed: {string.Join("\n", failures.Distinct())}");
            var lockFile = Path.Combine(folder, "lock");
            Assert.IsTrue(failures.All(failure => failure.StartsWith("Failed") && failure.Contains(lockFile)),
                string.Join("\n", failures));
            await AssertStored("count", Bytes("100"), null);
        }

        [Test]
        public async Task TwoCopiesOfTheGameSeeEachOther()
        {
            var one = new Saves(Backend).Open(Type);
            var two = new Saves(Reopen(Backend)).Open(Type);
            Assert.AreEqual(SaveStatus.Done, (await one.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            await two.LoadAsync();
            Assert.AreEqual(SaveStatus.Done, (await one.SaveAsync(new SavesTests.Purse { Cash = 2 })).Status);
            var answer = await two.SaveAsync(new SavesTests.Purse { Cash = 3 });
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(2, SavesTests.Current(answer));
        }

        [Test]
        public async Task AFolderThatCannotBeMadeIsAnAnswer()
        {
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "file");
            File.WriteAllText(file, "in the way");
            var backend = new FileBackend(Path.Combine(file, "saves"));
            Assert.AreEqual(SaveStatus.Failed, (await backend.WriteAsync("fleet", Bytes("first"), null)).Status);
            Assert.AreEqual(SaveStatus.Failed, (await backend.ReadAsync("fleet", false)).Status);
        }

        [Test]
        public async Task ALayoutOfTheFutureIsLeftAlone()
        {
            Directory.CreateDirectory(folder);
            var future = Encoding.ASCII.GetBytes("copy 2 something else\n");
            File.WriteAllBytes(FirstCopy, future);
            Assert.AreEqual(SaveStatus.NewerVersion, (await Backend.ReadAsync("fleet", false)).Status);
            Assert.AreEqual(SaveStatus.NewerVersion, (await Backend.WriteAsync("fleet", Bytes("first"), null)).Status);
            CollectionAssert.AreEqual(future, File.ReadAllBytes(FirstCopy));
        }

        [Test]
        public async Task OtherFilesInTheFolderAreNotSaves()
        {
            Directory.CreateDirectory(folder);
            foreach (var name in new[] { "save.txt", "fleet.a", "save.a", "notes" })
            {
                File.WriteAllText(Path.Combine(folder, name), "copy 1");
            }

            await Write("fleet", "first", null);
            await AssertListed("", "fleet");
        }

        // What a power cut may leave of a write: the first line still zeros, and of the rest any part in any order.
        private static IEnumerable<byte[]> CutsOf(byte[] whole)
        {
            var open = whole.Select((value, at) => at < 128 ? (byte)0 : value).ToArray();
            for (var length = 0; length <= open.Length; length++)
            {
                yield return open.Take(length).ToArray();
            }

            for (var from = 128; from < open.Length; from++)
            {
                yield return open.Select((value, at) => at >= from ? (byte)0 : value).ToArray();
                yield return open.Select((value, at) => at <= from ? (byte)0 : value).ToArray();
            }
        }

        private async Task AssertKept(byte[] file)
        {
            File.WriteAllBytes(SecondCopy, file);
            var read = await Backend.ReadAsync("fleet", false);
            // One damaged byte can make the layout's number a higher one.
            Assert.That(read.Status, Is.EqualTo(SaveStatus.Unreadable).Or.EqualTo(SaveStatus.NewerVersion));
            CollectionAssert.AreEqual(file, read.Bytes);
            Assert.AreEqual("first", Text((await Backend.ReadAsync("fleet", true)).Bytes));
            Assert.AreEqual(read.Status, (await Backend.WriteAsync("fleet", Bytes("third"), read.Revision)).Status);
            CollectionAssert.AreEqual(file, File.ReadAllBytes(SecondCopy));
        }

        private async Task AssertGoesOn(string revision)
        {
            var second = await Write("fleet", "second", revision);
            await AssertStored("fleet", Bytes("second"), second);
        }
    }
}

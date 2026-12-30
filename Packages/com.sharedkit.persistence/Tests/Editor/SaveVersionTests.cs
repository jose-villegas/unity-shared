using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence.Testing;

namespace Shared.Persistence.Tests
{
    public sealed class SaveVersionTests
    {
        private FakeBackend server;

        [SetUp]
        public void SetUp()
        {
            server = new FakeBackend();
        }

        [Test]
        public async Task OldVersionsAreReadStepByStep()
        {
            await Open(new SaveType<CoinsV1>("purse", 1)).SaveAsync(new CoinsV1 { Coins = 3 });
            Assert.AreEqual(300, await Cash());
            await Open(Third()).DeleteAsync();
            await Open(new SaveType<PurseV2>("purse", 2)).SaveAsync(new PurseV2 { Cents = 250 });

            var document = Open(Third());
            Assert.IsTrue((await document.LoadAsync()).TryGetCurrent(out var current));
            Assert.AreEqual("250", current.Value.Text);
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(current.Value)).Status);
            Assert.AreEqual("250", (await Load(Third())).Text);
        }

        [Test]
        public async Task ANewerVersionIsNeitherReadNorOverwritten()
        {
            var newer = Open(Third());
            await newer.SaveAsync(new Purse { Text = "9" });
            var document = Open(new SaveType<PurseV2>("purse", 2));

            // Once without and once after a load.
            for (var i = 0; i < 2; i++)
            {
                var save = await document.SaveAsync(new PurseV2());
                Assert.AreEqual(SaveStatus.NewerVersion, save.Status);
                Assert.IsFalse(save.NothingStored);
                Assert.AreEqual(SaveStatus.NewerVersion, (await document.LoadAsync()).Status);
            }

            Assert.AreEqual("9", (await Load(Third())).Text);
        }

        [TestCase("")]
        [TestCase("not a save at all")]
        [TestCase("save 1 json 3 id 0")]
        [TestCase("save 1 json 3 id 0\n")]
        [TestCase("save 1 json 3 id 0\n{\"Text\":")]
        [TestCase("save 1 json three id 0\n{\"Text\":\"1\"}")]
        [TestCase("save 1 json 0 id 0\n{\"Text\":\"1\"}")]
        [TestCase("save 1 json 3 id 99999999999999999\n{\"Text\":\"1\"}")]
        [TestCase("save 1 other 3 id 0\n{\"Text\":\"1\"}")]
        [TestCase("save 1 json 3 id 0\n{\"Text\":\"not a number\"}")]
        [TestCase("save 1 json 2 id 0\n{\"Cents\":-1}")]
        public async Task WhatCannotBeReadIsKept(string stored)
        {
            var bytes = Encoding.UTF8.GetBytes(stored);
            await server.Elsewhere.WriteAsync("purse", bytes, null);
            var document = Open(Third());

            Assert.AreEqual(SaveStatus.Unreadable, (await document.SaveAsync(new Purse { Text = "1" })).Status, "Unseen");
            var loaded = await document.LoadAsync();
            Assert.AreEqual(SaveStatus.Unreadable, loaded.Status);
            Assert.IsNotEmpty(loaded.Detail);
            Assert.IsFalse(loaded.NothingStored);
            Assert.AreEqual(SaveStatus.Unreadable, (await document.SaveAsync(new Purse { Text = "1" })).Status);
            Assert.That(() => document.Rebase(loaded), Throws.ArgumentException, "Nobody gave it up");
            CollectionAssert.AreEqual(bytes, (await server.Elsewhere.ReadAsync("purse", false)).Bytes);

            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
            Assert.IsTrue(aside.NothingStored);
            Assert.That(aside.Detail, Does.StartWith("purse.kept-"));
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new Purse { Text = "1" })).Status);
            CollectionAssert.AreEqual(bytes, (await server.Elsewhere.ReadAsync(aside.Detail, false)).Bytes);
        }

        [Test]
        public async Task ALayoutOfTheFutureIsANewerVersion()
        {
            await server.Elsewhere.WriteAsync("purse", Encoding.UTF8.GetBytes("save 2 whatever\n{}"), null);
            Assert.AreEqual(SaveStatus.NewerVersion, (await Open(Third()).LoadAsync()).Status);
        }

        [Test]
        public async Task AnUnreadableSaveBringsTheOneBefore()
        {
            var document = Open(Third());
            await document.SaveAsync(new Purse { Text = "7" });
            var good = await server.Elsewhere.ReadAsync("purse", false);
            await server.Elsewhere.WriteAsync("purse", new byte[] { 1, 2, 3 }, good.Revision);

            var loaded = await document.LoadAsync();
            Assert.AreEqual(SaveStatus.Unreadable, loaded.Status);
            Assert.IsTrue(loaded.TryGetCurrent(out var before));
            Assert.AreEqual("7", before.Value.Text);

            await document.SetAsideAsync();
            await document.SaveAsync(before.Value);
            Assert.AreEqual("7", (await Load(Third())).Text);
        }

        [Test]
        public async Task WhatWasGivenUpStaysUntilTheNextSaveIsStored()
        {
            await SaveThenDamage();
            var document = Open(Third());
            var loaded = await document.LoadAsync();
            document.GiveUp(loaded);
            Assert.AreEqual(SaveStatus.Failed, (await document.SaveAsync(new Purse { Text = "impossible" })).Status);
            await AssertStillOffered();
            server.AnswerNext(SaveStatus.Failed, "full");
            Assert.AreEqual(SaveStatus.Failed, (await document.SaveAsync(new Purse { Text = "9" })).Status);
            await AssertStillOffered();
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new Purse { Text = "9" })).Status);
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new Purse { Text = "10" })).Status);
            Assert.AreEqual(10, await Cash());
            Assert.That(() => document.GiveUp(new SaveAnswer<Purse>(SaveStatus.Done)), Throws.ArgumentException);
        }

        // It is one state that is given up, not whatever is stored under the name.
        [Test]
        public async Task GivingUpOneStateGivesUpNoOther([Values] bool laterVersion)
        {
            await SaveThenDamage();
            var document = Open(Third());
            document.GiveUp(await document.LoadAsync());
            var stored = await server.Elsewhere.ReadAsync("purse", false);
            var other = Encoding.UTF8.GetBytes(laterVersion ? "save 1 json 4 id 0\n{}" : "another");
            await server.Elsewhere.WriteAsync("purse", other, stored.Revision);
            var status = laterVersion ? SaveStatus.NewerVersion : SaveStatus.Unreadable;
            for (var i = 0; i < 2; i++)
            {
                Assert.AreEqual(status, (await document.SaveAsync(new Purse { Text = "9" })).Status);
                Assert.AreEqual(status, (await document.LoadAsync()).Status);
            }

            CollectionAssert.AreEqual(other, (await server.Elsewhere.ReadAsync("purse", false)).Bytes);
        }

        // The app may be gone before the game saves again, so what was offered has to be stored somewhere.
        [Test]
        public async Task SettingAsideKeepsTheStateBeforeToo()
        {
            await SaveThenDamage();
            var aside = await Open(Third()).SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);

            Assert.AreEqual(SaveStatus.Missing, (await Open(Third()).LoadAsync()).Status);
            Assert.AreEqual("7", (await Load(Third().Named(aside.Detail + "-older"))).Text);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 },
                (await server.Elsewhere.ReadAsync(aside.Detail, false)).Bytes);
            Assert.AreEqual(2, (await server.Elsewhere.ListAsync("purse.kept-")).Names.Count);
        }

        [Test]
        public async Task NothingIsSetAsideWhileTheStateBeforeCannotBeRead()
        {
            await SaveThenDamage();
            var document = new Saves(new WithoutOlder(server)).Open(Third());
            var loaded = await document.LoadAsync();
            Assert.AreEqual(SaveStatus.Failed, loaded.Status, "Not the same as having none");
            Assert.That(loaded.Detail, Does.Contain("locked"));
            Assert.That(() => document.GiveUp(loaded), Throws.ArgumentException);
            Assert.AreEqual(SaveStatus.Failed, (await document.SaveAsync(new Purse { Text = "9" })).Status);

            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Failed, aside.Status);
            Assert.That(aside.Detail, Does.Contain("locked"));
            await AssertStillOffered();
        }

        [Test]
        public async Task NothingIsDeletedIfTheStateBeforeCannotBeKept()
        {
            await SaveThenDamage();
            server.AnswerNext(SaveStatus.Failed, "full");
            Assert.AreEqual(SaveStatus.Failed, (await Open(Third()).SetAsideAsync()).Status);
            await AssertStillOffered();
        }

        [TestCase(1, 0, SaveStatus.Failed)]
        [TestCase(2, 0, SaveStatus.Failed)]
        [TestCase(0, 1, SaveStatus.Failed)]
        [TestCase(1, 0, SaveStatus.NoAnswer)]
        [TestCase(2, 0, SaveStatus.NoAnswer)]
        [TestCase(0, 1, SaveStatus.NoAnswer)]
        public async Task SettingAsideAgainAfterItFailedLeavesNoSecondCopies(int write, int delete, SaveStatus how)
        {
            await SaveThenDamage();
            var stopping = new Stopping(server) { StopWrite = write, StopDelete = delete, How = how };
            var document = new Saves(stopping).Open(Third());
            Assert.AreEqual(how, (await document.SetAsideAsync()).Status);
            await AssertStillOffered();

            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
            CollectionAssert.AreEqual(new[] { aside.Detail, aside.Detail + "-older" },
                (await server.Elsewhere.ListAsync("purse")).Names);
            Assert.AreEqual("7", (await Load(Third().Named(aside.Detail + "-older"))).Text);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 },
                (await server.Elsewhere.ReadAsync(aside.Detail, false)).Bytes);

            await server.Elsewhere.WriteAsync("purse", new byte[] { 4 }, null);
            Assert.AreNotEqual(aside.Detail, (await document.SetAsideAsync()).Detail, "Another save, another name");
        }

        [Test]
        public async Task SettingAsideAnotherSaveThanTheFirstTimeKeepsBoth()
        {
            await server.Elsewhere.WriteAsync("purse", new byte[] { 1 }, null);
            var stopping = new Stopping(server) { StopDelete = 1, How = SaveStatus.Failed };
            var document = new Saves(stopping).Open(Third());
            await document.SetAsideAsync();
            var first = (await server.Elsewhere.ListAsync("purse.kept-")).Names.Single();
            await server.Elsewhere.WriteAsync("purse", new byte[] { 2 },
                (await server.Elsewhere.ReadAsync("purse", false)).Revision);

            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
            Assert.AreNotEqual(first, aside.Detail);
            CollectionAssert.AreEqual(new byte[] { 1 }, (await server.Elsewhere.ReadAsync(first, false)).Bytes);
            CollectionAssert.AreEqual(new byte[] { 2 }, (await server.Elsewhere.ReadAsync(aside.Detail, false)).Bytes);
        }

        [Test]
        public async Task ADamagedCopyFromTheFirstTryIsNotInTheWay()
        {
            await server.Elsewhere.WriteAsync("purse", new byte[] { 1 }, null);
            var damaging = new Stopping(server) { StopWrite = 1, How = SaveStatus.NoAnswer };
            var document = new Saves(damaging).Open(Third());
            await document.SetAsideAsync();
            damaging.DamagedName = (await server.Elsewhere.ListAsync("purse.kept-")).Names.Single();

            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
            Assert.AreNotEqual(damaging.DamagedName, aside.Detail);
        }

        // Backends that keep their own check of the bytes say so when they are asked to write, too.
        [Test]
        public async Task ADamagedCopyInAFileIsNotInTheWayEither()
        {
            var folder = Path.Combine(Path.GetTempPath(), "persistence-" + Guid.NewGuid().ToString("N"));
            try
            {
                var files = new FileBackend(folder);
                await files.WriteAsync("purse", new byte[] { 1 }, null);
                var stopping = new Stopping(files) { StopDelete = 1, How = SaveStatus.Failed };
                var document = new Saves(stopping).Open(Third());
                Assert.AreEqual(SaveStatus.Failed, (await document.SetAsideAsync()).Status);
                var first = (await files.ListAsync("purse.kept-")).Names.Single();
                var path = Directory.GetFiles(folder, "save.purse.kept-*").Single();
                var damaged = File.ReadAllBytes(path);
                damaged[damaged.Length - 1] ^= 4;
                File.WriteAllBytes(path, damaged);

                var aside = await document.SetAsideAsync();
                Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
                Assert.AreNotEqual(first, aside.Detail);
                CollectionAssert.AreEqual(new byte[] { 1 }, (await files.ReadAsync(aside.Detail, false)).Bytes);
                CollectionAssert.AreEqual(damaged, File.ReadAllBytes(path), "Nothing is written over");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public async Task WhatWasSetAsideKeepsAShortNameWhenSetAsideAgain()
        {
            var name = new string('n', 64);
            await server.Elsewhere.WriteAsync(name, new byte[] { 1 }, null);
            for (var i = 0; i < 4; i++)
            {
                var aside = await Open(Third().Named(name)).SetAsideAsync();
                Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
                name = aside.Detail;
            }

            Assert.That((name + "-older").Length, Is.LessThanOrEqualTo(128));
        }

        [Test]
        public async Task KeptSavesAreListedReadAndDeleted()
        {
            var document = Open(Third());
            await server.Elsewhere.WriteAsync("purse", new byte[] { 1 }, null);
            await document.SetAsideAsync();
            await server.Elsewhere.WriteAsync("purse", new byte[] { 2 }, null);
            await document.SetAsideAsync();

            var saves = new Saves(server);
            var names = (await saves.ListAsync("purse.kept-")).Names;
            Assert.AreEqual(2, names.Distinct().Count());
            var kept = saves.Open(Third().Named(names[0]));
            Assert.AreEqual(SaveStatus.Unreadable, (await kept.LoadAsync()).Status);
            Assert.AreEqual(SaveStatus.Done, (await kept.DeleteAsync()).Status);
            Assert.AreEqual(1, (await saves.ListAsync("purse.kept-")).Names.Count);
        }

        [Test]
        public async Task OnlyWhatCannotBeReadIsSetAside()
        {
            var document = Open(Third());
            Assert.AreEqual(SaveStatus.Missing, (await document.SetAsideAsync()).Status);
            await document.SaveAsync(new Purse { Text = "7" });
            Assert.AreEqual(SaveStatus.Conflict, (await document.SetAsideAsync()).Status);
            Assert.AreEqual("7", (await Load(Third())).Text);
        }

        [Test]
        public async Task ASetAsideThatFailsHalfwayLosesNothing()
        {
            await server.Elsewhere.WriteAsync("purse", new byte[] { 1 }, null);
            var document = Open(Third());
            server.AnswerNext(SaveStatus.Failed, "full");
            var answer = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Failed, answer.Status);
            Assert.AreEqual(SaveStatus.Unreadable, (await document.LoadAsync()).Status);
        }

        [Test]
        public async Task ADocumentTheGameCouldNotLoadIsNotSaved()
        {
            var document = Open(Third());
            await document.SaveAsync(new Purse { Text = "7" });
            var answer = await document.SaveAsync(new Purse { Text = "not a number" });
            Assert.AreEqual(SaveStatus.Failed, answer.Status);
            Assert.That(answer.Detail, Does.Contain("no number"));
            Assert.AreEqual("7", (await Load(Third())).Text);
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new Purse { Text = "8" })).Status);
        }

        [Test]
        public void StepsHaveToFit()
        {
            Assert.That(() => Third().Upgrade<PurseV2, Purse>(3, old => null), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => Third().Upgrade<PurseV2, Purse>(2, old => null), Throws.ArgumentException, "Twice");
            Assert.That(() => new SaveType<Purse>("purse", 3).Upgrade<CoinsV1, PurseV2>(2, old => null),
                Throws.ArgumentException, "The last one makes the document");
            Assert.That(() => new SaveType<Purse>("purse", 3)
                    .Upgrade<PurseV2, Purse>(2, old => null)
                    .Upgrade<CoinsV1, CoinsV1>(1, old => old),
                Throws.ArgumentException);
        }

        [Test]
        public void AMissingStepIsFoundByATest()
        {
            Third().RequireStepsFrom(1);
            new SaveType<Purse>("purse", 1).RequireStepsFrom(1);
            var gap = new SaveType<Purse>("purse", 3).Upgrade<PurseV2, Purse>(2, old => null);
            gap.RequireStepsFrom(2);
            Assert.That(() => gap.RequireStepsFrom(1), Throws.InvalidOperationException.With.Message.Contains("version 1"));
            Assert.That(() => gap.RequireStepsFrom(0), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        private async Task SaveThenDamage()
        {
            await Open(Third()).SaveAsync(new Purse { Text = "7" });
            var good = await server.Elsewhere.ReadAsync("purse", false);
            await server.Elsewhere.WriteAsync("purse", new byte[] { 1, 2, 3 }, good.Revision);
        }

        private async Task AssertStillOffered()
        {
            var loaded = await Open(Third()).LoadAsync();
            Assert.AreEqual(SaveStatus.Unreadable, loaded.Status);
            Assert.IsTrue(loaded.TryGetCurrent(out var before));
            Assert.AreEqual("7", before.Value.Text);
        }

        private static SaveType<Purse> Third()
        {
            return new SaveType<Purse>("purse", 3)
                .Upgrade<CoinsV1, PurseV2>(1, old => new PurseV2 { Cents = old.Coins * 100 })
                .Upgrade<PurseV2, Purse>(2, old => new Purse { Text = old.Cents.ToString() })
                .Check(purse => int.TryParse(purse.Text, out var cents) && cents >= 0 ? null : "Text is no number");
        }

        private ISaveDocument<T> Open<T>(SaveType<T> type) where T : class
        {
            return new Saves(server).Open(type);
        }

        private async Task<T> Load<T>(SaveType<T> type) where T : class
        {
            var answer = await Open(type).LoadAsync();
            Assert.AreEqual(SaveStatus.Done, answer.Status, answer.Detail);
            answer.TryGetCurrent(out var current);
            return current.Value;
        }

        private async Task<int> Cash()
        {
            return int.Parse((await Load(Third())).Text);
        }

        private sealed class WithoutOlder : ISaveBackend
        {
            private readonly ISaveBackend real;

            public BackendTraits Traits => real.Traits;

            internal WithoutOlder(ISaveBackend real)
            {
                this.real = real;
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                return older
                    ? Task.FromResult(new BackendAnswer(SaveStatus.Failed, detail: "locked"))
                    : real.ReadAsync(name, false);
            }

            public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
            {
                return real.WriteAsync(name, bytes, expected);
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

        /// <summary>Carries out one write or delete without saying so, or not at all.</summary>
        private sealed class Stopping : ISaveBackend
        {
            private readonly ISaveBackend real;

            internal int StopWrite;
            internal int StopDelete;
            internal SaveStatus How;
            internal string DamagedName;

            public BackendTraits Traits => real.Traits;

            internal Stopping(ISaveBackend real)
            {
                this.real = real;
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                return name == DamagedName
                    ? Task.FromResult(new BackendAnswer(SaveStatus.Unreadable, new byte[] { 0 }, "damaged"))
                    : real.ReadAsync(name, older);
            }

            public async Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
            {
                if (--StopWrite != 0)
                {
                    return await real.WriteAsync(name, bytes, expected);
                }

                if (How == SaveStatus.NoAnswer)
                {
                    await real.WriteAsync(name, bytes, expected);
                }

                return new BackendAnswer(How);
            }

            public Task<BackendAnswer> DeleteAsync(string name, string expected)
            {
                return --StopDelete == 0 ? Task.FromResult(new BackendAnswer(How)) : real.DeleteAsync(name, expected);
            }

            public Task<SaveList> ListAsync(string prefix)
            {
                return real.ListAsync(prefix);
            }
        }

        [Serializable]
        internal sealed class CoinsV1
        {
            public int Coins;
        }

        [Serializable]
        internal sealed class PurseV2
        {
            public int Cents;
        }

        [Serializable]
        internal sealed class Purse
        {
            public string Text;
        }
    }
}

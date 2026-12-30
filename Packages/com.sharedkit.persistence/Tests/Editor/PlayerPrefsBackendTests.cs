using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence.Testing;
using UnityEngine;

namespace Shared.Persistence.Tests
{
    /// <summary>
    /// Over the real PlayerPrefs, which every editor of a project on this machine shares: under keys of its own, all of
    /// them removed again.
    /// </summary>
    public sealed class PlayerPrefsBackendTests : SaveBackendContract
    {
        private static readonly SaveType<SavesTests.Purse> Type = new SaveType<SavesTests.Purse>("fleet", 1);

        private readonly List<string> prefixes = new();

        private string prefix;

        protected override int LargestSave => 1400;

        protected override ISaveBackend MakeEmpty()
        {
            RealStoreAccess.Open();
            prefix = NewPrefix();
            return new PlayerPrefsBackend(prefix);
        }

        protected override ISaveBackend Reopen(ISaveBackend backend)
        {
            return new PlayerPrefsBackend(prefix);
        }

        protected override ISaveBackend MakeOtherAccount(ISaveBackend backend)
        {
            return new PlayerPrefsBackend(NewPrefix());
        }

        [TearDown]
        public void RemoveKeys()
        {
            // First, so that a failed clean-up can't leave the real store open.
            RealStoreAccess.Restore();
            foreach (var own in prefixes)
            {
                foreach (var name in PlayerPrefs.GetString(own + "#names").Split('\n'))
                {
                    PlayerPrefs.DeleteKey(own + name);
                }

                PlayerPrefs.DeleteKey(own + "#names");
            }

            prefixes.Clear();
            PlayerPrefs.Save();
        }

        [Test]
        public async Task ASaveThatIsTooLargeIsRefusedWhole()
        {
            var first = await Write("fleet", "first", null);
            var answer = await Backend.WriteAsync("fleet", new byte[1500], first);
            Assert.AreEqual(SaveStatus.Failed, answer.Status);
            Assert.That(answer.Detail, Does.Contain("2048"));
            await AssertStored("fleet", Bytes("first"), first);

            var roomier = new PlayerPrefsBackend(prefix, 4096);
            Assert.AreEqual(SaveStatus.Done, (await roomier.WriteAsync("fleet", new byte[1500], first)).Status);
        }

        [TestCase("")]
        [TestCase("not a save")]
        [TestCase("bm90IGEgc2F2ZQ==")]
        public async Task ADamagedValueIsUnreadableAndCanBeSetAside(string damaged)
        {
            await Write("fleet", "first", null);
            PlayerPrefs.SetString(prefix + "fleet", damaged);
            var document = new Saves(Backend).Open(Type);
            Assert.AreEqual(SaveStatus.Unreadable, (await document.LoadAsync()).Status);
            Assert.AreEqual(SaveStatus.Unreadable, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            Assert.AreEqual(damaged, PlayerPrefs.GetString(prefix + "fleet"));

            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            await AssertListed("", "fleet", aside.Detail);
        }

        [Test]
        public async Task ADamagedValueThatWasGivenUpIsReplaced()
        {
            await Write("fleet", "first", null);
            PlayerPrefs.SetString(prefix + "fleet", "not a save");
            var document = new Saves(Backend).Open(Type);
            document.GiveUp(await document.LoadAsync());
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
            Assert.AreEqual(1, SavesTests.Current(await new Saves(Reopen(Backend)).Open(Type).LoadAsync()));
        }

        // What is set aside is longer than it was, as it gets a line of its own.
        [TestCase('!')]
        [TestCase('A')]
        public async Task ADamagedSaveAsLongAsTheyGetCanBeSetAside(char damage)
        {
            await Write("fleet", new string('x', 1408), null);
            var damaged = PlayerPrefs.GetString(prefix + "fleet").ToCharArray();
            Assert.AreEqual(PlayerPrefsBackend.UsualLongestText, damaged.Length);
            damaged[2000] = damaged[2000] == damage ? 'B' : damage;
            PlayerPrefs.SetString(prefix + "fleet", new string(damaged));
            var before = await Backend.ReadAsync("fleet", false);
            Assert.AreEqual(SaveStatus.Unreadable, before.Status);

            var document = new Saves(Backend).Open(Type);
            var aside = await document.SetAsideAsync();
            Assert.AreEqual(SaveStatus.Done, aside.Status, aside.Detail);
            CollectionAssert.AreEqual(before.Bytes, (await Backend.ReadAsync(aside.Detail, false)).Bytes);
            Assert.AreEqual(SaveStatus.Done, (await document.SaveAsync(new SavesTests.Purse { Cash = 1 })).Status);
        }

        // The backend's own answer: a document asks for the state first and stops there.
        [TestCase("")]
        [TestCase("not a save")]
        public async Task ADamagedValueIsNotWrittenOver(string damaged)
        {
            PlayerPrefs.SetString(prefix + "fleet", damaged);
            Assert.AreEqual(SaveStatus.Unreadable, (await Backend.WriteAsync("fleet", Bytes("new"), null)).Status);
            Assert.AreEqual(damaged, PlayerPrefs.GetString(prefix + "fleet"));
            PlayerPrefs.DeleteKey(prefix + "fleet");
        }

        // The README says so.
        [TestCase(20, SaveStatus.Done)]
        [TestCase(40, SaveStatus.Failed)]
        public async Task AboutTwentySettingsFit(int count, SaveStatus expected)
        {
            var settings = await Settings.OpenAsync(new Saves(Backend), "settings");
            for (var i = 0; i < count; i++)
            {
                settings.SetFloat("MyGame.Volume." + i, 1f / (i + 3));
            }

            Assert.AreEqual(expected, (await settings.SaveAsync()).Status);
        }

        [Test]
        public async Task DeletingLeavesNoKeyBehind()
        {
            var first = await Write("fleet", "first", null);
            Assert.AreEqual(SaveStatus.Done, (await Backend.DeleteAsync("fleet", first)).Status);
            Assert.IsFalse(PlayerPrefs.HasKey(prefix + "fleet"));
            Assert.IsFalse(PlayerPrefs.HasKey(prefix + "#names"));
        }

        [Test]
        public async Task AChangedCharacterIsNoticedOrChangesNothing()
        {
            await Write("fleet", "first", null);
            var whole = PlayerPrefs.GetString(prefix + "fleet");
            for (var at = 0; at < whole.Length; at++)
            {
                var changed = whole.ToCharArray();
                changed[at] = changed[at] == 'A' ? 'B' : 'A';
                PlayerPrefs.SetString(prefix + "fleet", new string(changed));
                var read = await Backend.ReadAsync("fleet", false);

                // The last character has bits that stand for nothing.
                Assert.IsTrue(read.Status != SaveStatus.Done || Text(read.Bytes) == "first", $"At {at}");
            }
        }

        [Test]
        public async Task ASaveMissingFromTheListIsStillFoundAndListedAgain()
        {
            var first = await Write("fleet", "first", null);
            PlayerPrefs.DeleteKey(prefix + "#names");
            await AssertStored("fleet", Bytes("first"), first);
            await Write("fleet", "second", first);
            await AssertListed("", "fleet");
        }

        [Test]
        public void TheGameNamesItsKeys()
        {
            Assert.That(() => new PlayerPrefsBackend(null), Throws.ArgumentException);
            Assert.That(() => new PlayerPrefsBackend(""), Throws.ArgumentException);
            Assert.That(() => new PlayerPrefsBackend("a", 0), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        private string NewPrefix()
        {
            var own = "Shared.Persistence.Tests." + Guid.NewGuid().ToString("N") + ".";
            prefixes.Add(own);
            return own;
        }
    }
}

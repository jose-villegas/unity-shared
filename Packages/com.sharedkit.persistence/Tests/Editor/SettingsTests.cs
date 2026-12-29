using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence.Testing;
using UnityEngine;

namespace Shared.Persistence.Tests
{
    public sealed class SettingsTests
    {
        private FakeBackend server;
        private OldStore old;

        [SetUp]
        public void SetUp()
        {
            server = new FakeBackend();
            old = new OldStore();
        }

        [TestCase("")]
        [TestCase("de-DE")]
        [TestCase("ar-SA")]
        public async Task EveryKindComesBackExactly(string culture)
        {
            var usual = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            try
            {
                await AssertEveryKindComesBack();
            }
            finally
            {
                CultureInfo.CurrentCulture = usual;
            }
        }

        private async Task AssertEveryKindComesBack()
        {
            var floats = new[] { 0f, 0.1f, -1234.5f, 1f / 3f, float.Epsilon, float.MaxValue, float.MinValue, 1e-38f, float.NaN,
                float.PositiveInfinity, float.NegativeInfinity };
            var texts = new[] { "", " es-419 ", "\"\\\n\t", "\u6587\ud83d\ude80" };
            var settings = await Open();
            settings.SetInt("low", int.MinValue);
            settings.SetInt("high", int.MaxValue);
            settings.SetFloat("minus zero", -0f);
            settings.SetString("null", null);
            for (var i = 0; i < floats.Length; i++)
            {
                settings.SetFloat("float" + i, floats[i]);
            }

            for (var i = 0; i < texts.Length; i++)
            {
                settings.SetString("text" + i, texts[i]);
            }

            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            settings = await Open();
            Assert.AreEqual(int.MinValue, settings.GetInt("low", 0));
            Assert.AreEqual(int.MaxValue, settings.GetInt("high", 0));
            Assert.IsTrue(settings.GetFloat("minus zero", 7) == 0, "Unity's Mono writes it without the sign");
            Assert.AreEqual("", settings.GetString("null", "fallback"));
            var changed = floats.Where((value, i) =>
                !BitConverter.GetBytes(value).SequenceEqual(BitConverter.GetBytes(settings.GetFloat("float" + i, 7))));
            CollectionAssert.IsEmpty(changed);

            for (var i = 0; i < texts.Length; i++)
            {
                Assert.AreEqual(texts[i], settings.GetString("text" + i, "fallback"));
            }
        }

        [Test]
        public async Task WhatIsNotThereOrOfAnotherKindGivesTheFallback()
        {
            var settings = await Open();
            settings.SetInt("size", 130);
            Assert.AreEqual((130, 2f, "x"),
                (settings.GetInt("size", 1), settings.GetFloat("size", 2f), settings.GetString("size", "x")));
            Assert.IsTrue(settings.Has("size"));
            settings.Delete("size");
            Assert.IsFalse(settings.Has("size"));
            Assert.AreEqual(1, settings.GetInt("size", 1));
            Assert.That(() => settings.GetInt("", 1), Throws.ArgumentException);
            Assert.That(() => settings.SetInt(null, 1), Throws.ArgumentException);
        }

        [Test]
        public async Task AnEarlierBuildsSettingsAreReadUntilTheyAreSetHere()
        {
            old.Values["size"] = 130;
            old.Values["volume"] = 0.3f;
            old.Values["language"] = "ja";
            var settings = await Open();
            Assert.AreEqual(SaveStatus.Missing, settings.Opened.Status);
            Assert.AreEqual((130, 0.3f, "ja"),
                (settings.GetInt("size", 1), settings.GetFloat("volume", 1), settings.GetString("language", "")));
            Assert.AreEqual(5, settings.GetInt("language", 5), "Of another kind");

            settings.SetInt("size", 80);
            await settings.SaveAsync();
            settings = await Open();
            Assert.AreEqual((80, 0.3f), (settings.GetInt("size", 1), settings.GetFloat("volume", 1)));
            Assert.AreEqual(130, old.Values["size"], "The earlier build still finds its own");
        }

        [Test]
        public async Task WhatWasDeletedDoesNotComeBackFromAnEarlierBuild()
        {
            old.Values["language"] = "ja";
            var settings = await Open();
            settings.Delete("language");
            await settings.SaveAsync();
            settings = await Open();
            Assert.IsFalse(settings.Has("language"));
            Assert.AreEqual("", settings.GetString("language", ""));
            settings.SetString("language", "de");
            Assert.AreEqual("de", settings.GetString("language", ""));
        }

        [Test]
        public void OverTheDeviceTheyAreThereInTheFirstFrame()
        {
            var saves = new Saves(new MemoryBackend());
            var opening = Settings.OpenAsync(saves, "settings");
            Assert.IsTrue(opening.IsCompleted);
            opening.Result.SetInt("size", 80);
            var saving = opening.Result.SaveAsync();
            _ = saves.FlushAsync();
            Assert.IsTrue(saving.IsCompleted, "Paused: nothing behind an await may run");
            Assert.AreEqual(SaveStatus.Done, saving.Result.Status);
        }

        [Test]
        public async Task OverAServerTheGameWaitsOrPlaysOnAndNothingIsLostUnseen()
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            await settings.SaveAsync();

            server.HoldNext();
            var opening = Settings.OpenAsync(new Saves(server), "settings");
            Assert.IsFalse(opening.IsCompleted);
            server.Release();
            Assert.AreEqual(80, (await opening).GetInt("size", 1));

            server.IsOffline = true;
            settings = await Open();
            Assert.AreEqual(SaveStatus.Offline, settings.Opened.Status);
            Assert.AreEqual(1, settings.GetInt("size", 1));
            settings.SetInt("volume", 3);
            server.IsOffline = false;
            var answer = await settings.SaveAsync();
            Assert.AreEqual(SaveStatus.Conflict, answer.Status, "It never saw the 80");
            Assert.AreEqual(80, (await Open()).GetInt("size", 1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task AfterAConflictTheGameTakesOrKeeps(bool take)
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            await settings.SaveAsync();
            var elsewhere = await Open();
            elsewhere.SetInt("size", 130);
            await elsewhere.SaveAsync();

            settings.SetInt("size", 90);
            var answer = await settings.SaveAsync();
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(90, settings.GetInt("size", 1), "Nothing decided yet");
            if (take)
            {
                Assert.IsTrue(settings.Take(answer));
            }
            else
            {
                Assert.IsTrue(settings.Keep(answer));
            }

            Assert.AreEqual(take ? 130 : 90, settings.GetInt("size", 1));
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            Assert.AreEqual(take ? 130 : 90, (await Open()).GetInt("size", 1));
        }

        // Everything the player once chose would be gone, and the answer would be Done.
        [TestCase(true)]
        [TestCase(false)]
        public async Task SettingsNeverSeenAreNotReplacedByTheFewSetSince(bool signedOut)
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            settings.SetString("language", "ja");
            await settings.SaveAsync();

            server.IsSignedOut = signedOut;
            server.IsOffline = !signedOut;
            settings = await Open();
            Assert.AreEqual(signedOut ? SaveStatus.NotSignedIn : SaveStatus.Offline, settings.Opened.Status);
            server.IsSignedOut = server.IsOffline = false;
            settings.SetInt("size", 90);
            var answer = await settings.SaveAsync();
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.IsFalse(settings.Keep(answer));
            Assert.AreEqual(SaveStatus.Conflict, (await settings.SaveAsync()).Status, "Still not decided");
            Assert.AreEqual("ja", (await Open()).GetString("language", ""));

            Assert.IsTrue(settings.Take(answer));
            settings.SetInt("size", 90);
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            var stored = await Open();
            Assert.AreEqual((90, "ja"), (stored.GetInt("size", 1), stored.GetString("language", "")));
        }

        [Test]
        public async Task OnceStoredTheValuesHereAreSeen()
        {
            server.IsOffline = true;
            var settings = await Open();
            server.IsOffline = false;
            settings.SetInt("size", 80);
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status, "There was nothing");
            var elsewhere = await Open();
            elsewhere.SetInt("size", 130);
            await elsewhere.SaveAsync();
            settings.SetInt("size", 90);
            Assert.IsTrue(settings.Keep(await settings.SaveAsync()));
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
        }

        // The player changes something while the settings are still on their way.
        [Test]
        public async Task ASaveDuringALoadDoesNotReplaceWhatTheLoadBrings()
        {
            await StoreSizeAndLanguage();
            var settings = await OpenOffline();
            server.HoldNext();
            var loading = settings.LoadAsync();
            settings.SetInt("size", 90);
            var saving = settings.SaveAsync();
            Assert.IsFalse(saving.IsCompleted);
            server.Release();
            Assert.AreEqual(SaveStatus.Done, (await loading).Status);
            var answer = await saving;
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual("ja", settings.GetString("language", ""));
            Assert.IsFalse(settings.Keep(answer), "What was set is gone, as after every load");
            await AssertSavedWithTheLanguage(settings, answer);
        }

        [Test]
        public async Task ALoadGivenUpCountsAsNotSeen()
        {
            await StoreSizeAndLanguage();
            var settings = await OpenOffline();
            using var limit = new CancellationTokenSource();
            server.HoldNext();
            var loading = settings.LoadAsync(limit.Token);
            settings.SetInt("size", 90);
            var saving = settings.SaveAsync();
            limit.Cancel();
            await AssertCancelled(loading);
            server.Release();
            var answer = await saving;
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.IsFalse(settings.Keep(answer));
            await AssertSavedWithTheLanguage(settings, answer);
        }

        [Test]
        public async Task ALaterLoadGivenUpHidesNoChangeFromElsewhere()
        {
            await StoreSizeAndLanguage();
            var settings = await Open();
            var elsewhere = await Open();
            elsewhere.SetInt("volume", 3);
            await elsewhere.SaveAsync();

            using var limit = new CancellationTokenSource();
            server.HoldNext();
            var loading = settings.LoadAsync(limit.Token);
            limit.Cancel();
            await AssertCancelled(loading);
            server.Release();
            settings.SetInt("size", 90);
            var answer = await settings.SaveAsync();
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.AreEqual(3, (await Open()).GetInt("volume", 1));
            await AssertSavedWithTheLanguage(settings, answer);
            Assert.AreEqual(3, (await Open()).GetInt("volume", 1));
        }

        [Test]
        public async Task ASaveDuringALoadThatFailsIsMadeAfterIt()
        {
            var settings = await Open();
            server.HoldNext();
            var loading = settings.LoadAsync();
            settings.SetInt("size", 90);
            var saving = settings.SaveAsync();
            using var giveUp = new CancellationTokenSource();
            var givenUp = settings.SaveAsync(giveUp.Token);
            giveUp.Cancel();
            await AssertCancelled(givenUp);
            server.IsOffline = true;
            server.Release();
            Assert.AreEqual(SaveStatus.NoAnswer, (await loading).Status);
            Assert.AreEqual(SaveStatus.Offline, (await saving).Status);
            server.IsOffline = false;
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            Assert.AreEqual(90, (await Open()).GetInt("size", 1));
        }

        [Test]
        public async Task ASaveCancelledBeforeItWasAskedForDuringALoadIsNotMade()
        {
            var settings = await Open();
            server.HoldNext();
            using var limit = new CancellationTokenSource();
            var loading = settings.LoadAsync(limit.Token);
            settings.SetInt("size", 90);
            using var gone = new CancellationTokenSource();
            gone.Cancel();
            await AssertCancelled(settings.SaveAsync(gone.Token));
            limit.Cancel();
            await AssertCancelled(loading);
            server.Release();
            await settings.LoadAsync();
            Assert.AreEqual(0, server.Writes);
            Assert.AreEqual(SaveStatus.Missing, (await Open()).Opened.Status);
        }

        // The first load's answer to the save tells of values that the second load has replaced as well.
        [Test]
        public async Task AfterTwoLoadsThatEachOvertookASaveNeitherAnswerCanBeKept()
        {
            var settings = await Open();
            var answers = new List<SaveAnswer<SettingsSave>>();
            for (var volume = 3; volume < 5; volume++)
            {
                var elsewhere = await Open();
                elsewhere.SetInt("volume", volume);
                await elsewhere.SaveAsync();
                server.HoldNext();
                var loading = settings.LoadAsync();
                settings.SetInt("size", 90);
                var saving = settings.SaveAsync();
                server.Release();
                await loading;
                answers.Add(await saving);
            }

            foreach (var answer in answers)
            {
                Assert.AreEqual(SaveStatus.Conflict, answer.Status);
                Assert.IsFalse(settings.Keep(answer));
            }

            Assert.AreEqual((4, 1), (settings.GetInt("volume", 1), settings.GetInt("size", 1)));
        }

        [Test]
        public async Task WhatWasKeptIsNoLongerKeptOnceALoadHasReplacedIt()
        {
            var (settings, answer) = await RunIntoAConflict();
            Assert.IsTrue(settings.Keep(answer));
            Assert.IsTrue(settings.Keep(answer), "Still the same values");
            await settings.LoadAsync();
            Assert.IsFalse(settings.Keep(answer));
        }

        // The game starts offline, and opens them once more while a button still holds the first.
        [Test]
        public async Task OpenedAgainTheyAreTheSame()
        {
            var saves = new Saves(server);
            server.IsOffline = true;
            var first = await Settings.OpenAsync(saves, "settings");
            Assert.AreEqual(SaveStatus.Offline, first.Opened.Status);
            server.IsOffline = false;
            var second = await Settings.OpenAsync(saves, "settings");
            Assert.AreSame(first, second);
            Assert.AreEqual(SaveStatus.Missing, first.Opened.Status);
            Assert.AreNotSame(first, await Settings.OpenAsync(saves, "other"));
            Assert.AreNotSame(first, await Settings.OpenAsync(new Saves(server), "settings"));
        }

        // A save waits for a load, an older conflict is taken meanwhile, and the load is given up.
        [Test]
        public async Task TakingDuringALoadIsToldToTheSaveThatWaits()
        {
            var (settings, answer) = await RunIntoAConflict();
            server.HoldNext();
            using var limit = new CancellationTokenSource();
            var loading = settings.LoadAsync(limit.Token);
            settings.SetInt("chosen", 1);
            var saving = settings.SaveAsync();
            Assert.IsTrue(settings.Take(answer));
            limit.Cancel();
            await AssertCancelled(loading);
            server.Release();
            Assert.AreEqual(SaveStatus.Conflict, (await saving).Status, "The choice is gone from here");
            settings.SetInt("chosen", 1);
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            Assert.AreEqual(1, (await Open()).GetInt("chosen", 0));
        }

        [Test]
        public async Task AnAnswerToAnEarlierSaveThatComesLastIsOld()
        {
            var document = new Scripted();
            var settings = await Settings.OpenAsync(document, "settings");
            var first = settings.SaveAsync();
            var second = settings.SaveAsync();
            document.Saves[1].SetResult(Stored(2));
            Assert.IsTrue(settings.Take(await second));
            document.Saves[0].SetResult(Stored(1));
            Assert.IsTrue(settings.Take(await first));
            Assert.AreEqual(2, settings.GetInt("size", 0));

            static SaveAnswer<SettingsSave> Stored(int size)
            {
                var save = new SettingsSave { Entries = { new SettingsEntry { Key = "size", Kind = "int", Text = size.ToString() } } };
                return new SaveAnswer<SettingsSave>(SaveStatus.Conflict, new Saved<SettingsSave>(save, size.ToString()));
            }
        }

        [Test]
        public async Task OpenedIsTheLastLoadThatBroughtTheSettings()
        {
            var saves = new Saves(server);
            server.IsOffline = true;
            var settings = await Settings.OpenAsync(saves, "settings");
            await settings.LoadAsync();
            Assert.AreEqual(SaveStatus.Offline, settings.Opened.Status);
            server.IsOffline = false;
            await settings.LoadAsync();
            Assert.AreEqual(SaveStatus.Missing, settings.Opened.Status);
            server.IsOffline = true;
            await Settings.OpenAsync(saves, "settings");
            Assert.AreEqual(SaveStatus.Missing, settings.Opened.Status, "They are still known");
        }

        // Both waited for the same answer, and the second hasn't come through when the game goes on from the first.
        [TestCase(true)]
        [TestCase(false)]
        public async Task TheSameAnswerComingLaterUndoesNothing(bool take)
        {
            var document = new Scripted();
            var settings = await Settings.OpenAsync(document, "settings");
            settings.SetInt("size", 90);
            var first = settings.SaveAsync();
            var second = settings.SaveAsync();
            var stored = new SettingsSave { Entries = { new SettingsEntry { Key = "size", Kind = "int", Text = "130" } } };
            var answer = new SaveAnswer<SettingsSave>(SaveStatus.Conflict, new Saved<SettingsSave>(stored, "2"));
            document.Saves[0].SetResult(answer);
            Assert.IsTrue(take ? settings.Take(await first) : settings.Keep(await first));
            settings.SetInt("size", 95);
            document.Saves[1].SetResult(answer);
            Assert.IsTrue(settings.Take(await second));
            Assert.AreEqual(95, settings.GetInt("size", 1));
        }

        // Two buttons pressed in a row, each doing what the README shows.
        [Test]
        public async Task TakingTheSameAnswerTwiceDoesNotUndoWhatWasSetInBetween()
        {
            var (settings, answer) = await RunIntoAConflict();
            Assert.IsTrue(settings.Take(answer));
            settings.SetInt("size", 90);
            Assert.IsTrue(settings.Take(answer));
            settings.SetInt("volume", 4);
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            var stored = await Open();
            Assert.AreEqual((90, 4, 7), (stored.GetInt("size", 1), stored.GetInt("volume", 1), stored.GetInt("elsewhere", 1)));
        }

        [Test]
        public async Task OfTwoSavesUnderWayTheSecondOnesAnswerUndoesNothing()
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            await settings.SaveAsync();
            var elsewhere = await Open();
            elsewhere.SetInt("size", 130);
            await elsewhere.SaveAsync();

            server.HoldNext();
            settings.SetInt("size", 90);
            var first = settings.SaveAsync();
            settings.SetInt("volume", 4);
            var second = settings.SaveAsync();
            server.Release();
            Assert.IsTrue(settings.Take(await first));
            settings.SetInt("size", 90);
            Assert.IsTrue(settings.Take(await second));
            settings.SetInt("volume", 4);
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            Assert.AreEqual((90, 4), (settings.GetInt("size", 1), settings.GetInt("volume", 1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task AnAnswerFromBeforeALoadOrAKeepIsOld(bool load)
        {
            var (settings, answer) = await RunIntoAConflict();
            if (load)
            {
                await settings.LoadAsync();
            }
            else
            {
                Assert.IsTrue(settings.Keep(answer));
            }

            settings.SetInt("size", 95);
            Assert.IsTrue(settings.Take(answer));
            Assert.AreEqual(95, settings.GetInt("size", 1));
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            Assert.AreEqual(95, (await Open()).GetInt("size", 1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task AConflictThatBringsNothingIsAskedAboutAgain(bool take)
        {
            var deaf = new Deaf(server);
            var settings = await Settings.OpenAsync(new Saves(deaf), "settings");
            settings.SetInt("size", 80);
            await settings.SaveAsync();
            var elsewhere = await Open();
            elsewhere.SetInt("size", 130);
            await elsewhere.SaveAsync();

            deaf.FailReads = true;
            settings.SetInt("size", 90);
            var answer = await settings.SaveAsync();
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.IsFalse(take ? settings.Take(answer) : settings.Keep(answer));
            Assert.AreEqual(90, settings.GetInt("size", 1));
            deaf.FailReads = false;
            answer = await settings.SaveAsync();
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            Assert.IsTrue(settings.Take(answer));
            Assert.AreEqual(130, settings.GetInt("size", 1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task ChangingAnAnswerChangesNoSetting(bool load)
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            var answer = await settings.SaveAsync();
            if (load)
            {
                answer = await settings.LoadAsync();
            }

            Assert.IsTrue(answer.TryGetCurrent(out var stored));
            stored.Value.Entries[0].Text = "1";
            stored.Value.Entries.Clear();
            Assert.AreEqual(80, settings.GetInt("size", 7));
        }

        [Test]
        public async Task ASecondConflictCanBeTakenLikeTheFirst()
        {
            var (settings, first) = await RunIntoAConflict();
            settings.Take(first);
            var elsewhere = await Open();
            elsewhere.SetInt("size", 60);
            await elsewhere.SaveAsync();
            settings.SetInt("size", 90);
            var second = await settings.SaveAsync();
            Assert.AreEqual(SaveStatus.Conflict, second.Status);
            Assert.IsTrue(settings.Take(second));
            Assert.AreEqual(60, settings.GetInt("size", 1));
        }

        [Test]
        public async Task AFailedLoadLeavesTheValuesAndAGoodOneReplacesThem()
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            await settings.SaveAsync();
            settings.SetInt("size", 90);
            server.IsOffline = true;
            var answer = await settings.LoadAsync();
            Assert.AreEqual(90, settings.GetInt("size", 1));
            Assert.IsFalse(settings.Take(answer));
            server.IsOffline = false;
            await settings.LoadAsync();
            Assert.AreEqual(80, settings.GetInt("size", 1));
        }

        [Test]
        public async Task FromUnreadableOnesTheStateBeforeCanBeTaken()
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            await settings.SaveAsync();
            var stored = await server.Elsewhere.ReadAsync("settings", false);
            await server.Elsewhere.WriteAsync("settings", new byte[] { 1 }, stored.Revision);

            settings = await Open();
            Assert.AreEqual(SaveStatus.Unreadable, settings.Opened.Status);
            Assert.AreEqual(1, settings.GetInt("size", 1));
            Assert.IsTrue(settings.Take(settings.Opened));
            Assert.AreEqual(80, settings.GetInt("size", 1));
            Assert.AreEqual(SaveStatus.Unreadable, (await settings.SaveAsync()).Status);
            Assert.AreEqual(SaveStatus.Done, (await settings.SetAsideAsync()).Status);
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            Assert.AreEqual(80, (await Open()).GetInt("size", 1));
        }

        [TestCase("{\"Entries\":[{\"Key\":\"\",\"Kind\":\"int\",\"Text\":\"1\"}]}")]
        [TestCase("{\"Entries\":[{\"Key\":\"a\",\"Kind\":\"int\",\"Text\":\"x\"}]}")]
        [TestCase("{\"Entries\":[{\"Key\":\"a\",\"Kind\":\"float\",\"Text\":\"\"}]}")]
        [TestCase("{\"Entries\":[{\"Key\":\"a\",\"Kind\":\"int\",\"Text\":\"1\"},{\"Key\":\"a\",\"Kind\":\"int\",\"Text\":\"2\"}]}")]
        public async Task BrokenEntriesAreUnreadable(string json)
        {
            await server.Elsewhere.WriteAsync("settings", Encoding.UTF8.GetBytes("save 1 json 1 id 0\n" + json), null);
            Assert.AreEqual(SaveStatus.Unreadable, (await Open()).Opened.Status);
        }

        [Test]
        public async Task AKindOfALaterVersionIsKept()
        {
            const string json = "{\"Entries\":[{\"Key\":\"a\",\"Kind\":\"long\",\"Text\":\"9\"}]}";
            await server.Elsewhere.WriteAsync("settings", Encoding.UTF8.GetBytes("save 1 json 1 id 0\n" + json), null);
            var settings = await Open();
            Assert.AreEqual(1, settings.GetInt("a", 1));
            settings.SetInt("b", 2);
            var answer = await settings.SaveAsync();
            Assert.IsTrue(answer.TryGetCurrent(out var stored));
            Assert.AreEqual("9", stored.Value.Entries.Single(entry => entry.Kind == "long").Text);
        }

        [Test]
        public void PlayerPrefsKeysReadWhatAnEarlierBuildLeft()
        {
            var own = "Shared.Persistence.Tests." + Guid.NewGuid().ToString("N") + ".";
            var keys = new[] { own + "size", own + "volume", own + "language" };
            RealStoreAccess.Open();
            try
            {
                PlayerPrefs.SetInt(keys[0], 130);
                PlayerPrefs.SetFloat(keys[1], 0.3f);
                PlayerPrefs.SetString(keys[2], "ja");
                var reader = new PlayerPrefsKeys();
                Assert.IsTrue(keys.All(reader.Has));
                Assert.IsFalse(reader.Has(own));
                Assert.AreEqual((130, 0.3f, "ja"),
                    (reader.GetInt(keys[0], 1), reader.GetFloat(keys[1], 1), reader.GetString(keys[2], "")));
                Assert.AreEqual(1, reader.GetInt(keys[2], 1), "Of another kind");
                Assert.AreEqual(1, reader.GetInt(own, 1));
            }
            finally
            {
                RealStoreAccess.Restore();
                foreach (var key in keys)
                {
                    PlayerPrefs.DeleteKey(key);
                }

                PlayerPrefs.Save();
            }
        }

        private async Task StoreSizeAndLanguage()
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            settings.SetString("language", "ja");
            await settings.SaveAsync();
        }

        private async Task<Settings> OpenOffline()
        {
            server.IsOffline = true;
            var settings = await Open();
            server.IsOffline = false;
            Assert.AreEqual(SaveStatus.Offline, settings.Opened.Status);
            return settings;
        }

        private async Task AssertSavedWithTheLanguage(Settings settings, SaveAnswer<SettingsSave> conflict)
        {
            Assert.AreEqual("ja", (await Open()).GetString("language", ""), "Still stored");
            Assert.IsTrue(settings.Take(conflict));
            settings.SetInt("size", 90);
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            var stored = await Open();
            Assert.AreEqual((90, "ja"), (stored.GetInt("size", 1), stored.GetString("language", "")));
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

        private async Task<(Settings Settings, SaveAnswer<SettingsSave> Answer)> RunIntoAConflict()
        {
            var settings = await Open();
            settings.SetInt("size", 80);
            await settings.SaveAsync();
            var elsewhere = await Open();
            elsewhere.SetInt("size", 130);
            elsewhere.SetInt("elsewhere", 7);
            await elsewhere.SaveAsync();
            settings.SetInt("size", 90);
            var answer = await settings.SaveAsync();
            Assert.AreEqual(SaveStatus.Conflict, answer.Status);
            return (settings, answer);
        }

        private Task<Settings> Open()
        {
            return Settings.OpenAsync(new Saves(server), "settings", old);
        }

        /// <summary>Nothing stored, and saves answered when the test says so.</summary>
        private sealed class Scripted : ISaves, ISaveDocument<SettingsSave>
        {
            internal readonly List<TaskCompletionSource<SaveAnswer<SettingsSave>>> Saves = new();

            public ISaveDocument<T> Open<T>(SaveType<T> type) where T : class
            {
                return (ISaveDocument<T>)(object)this;
            }

            public Task<SaveAnswer<SettingsSave>> LoadAsync(CancellationToken ct = default)
            {
                return Task.FromResult(new SaveAnswer<SettingsSave>(SaveStatus.Missing, nothingStored: true));
            }

            public Task<SaveAnswer<SettingsSave>> LoadOnWorkerAsync(CancellationToken ct = default)
            {
                throw new NotSupportedException();
            }

            public Task<SaveAnswer<SettingsSave>> SaveAsync(SettingsSave whole, CancellationToken ct = default)
            {
                Saves.Add(new TaskCompletionSource<SaveAnswer<SettingsSave>>());
                return Saves[Saves.Count - 1].Task;
            }

            public void GiveUp(SaveAnswer<SettingsSave> seen)
            {
                throw new NotSupportedException();
            }

            public void Rebase(SaveAnswer<SettingsSave> seen)
            {
            }

            public void Rebase(Saved<SettingsSave> seen)
            {
            }

            public Task<SaveAnswer<SettingsSave>> DeleteAsync(CancellationToken ct = default)
            {
                throw new NotSupportedException();
            }

            public Task<SaveAnswer<SettingsSave>> SetAsideAsync(CancellationToken ct = default)
            {
                throw new NotSupportedException();
            }

            public Task<SaveList> ListAsync(string prefix, CancellationToken ct = default)
            {
                throw new NotSupportedException();
            }

            public Task<SaveList> ListOnWorkerAsync(string prefix, CancellationToken ct = default)
            {
                throw new NotSupportedException();
            }

            public Task FlushAsync()
            {
                return Task.CompletedTask;
            }
        }

        private sealed class Deaf : ISaveBackend
        {
            private readonly ISaveBackend real;

            internal bool FailReads;

            public BackendTraits Traits => real.Traits;

            internal Deaf(ISaveBackend real)
            {
                this.real = real;
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                return FailReads ? Task.FromResult(new BackendAnswer(SaveStatus.Failed)) : real.ReadAsync(name, older);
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

        private sealed class OldStore : ISettingsReader
        {
            internal readonly Dictionary<string, object> Values = new();

            public bool Has(string key)
            {
                return Values.ContainsKey(key);
            }

            public int GetInt(string key, int fallback)
            {
                return Get(key, fallback);
            }

            public float GetFloat(string key, float fallback)
            {
                return Get(key, fallback);
            }

            public string GetString(string key, string fallback)
            {
                return Get(key, fallback);
            }

            private T Get<T>(string key, T fallback)
            {
                return Values.TryGetValue(key, out var value) && value is T own ? own : fallback;
            }
        }
    }
}

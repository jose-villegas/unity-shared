using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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

        [Test]
        public async Task EveryKindComesBackExactly()
        {
            var floats = new[] { 0f, 0.1f, 1f / 3f, float.Epsilon, float.MaxValue, float.MinValue, 1e-38f, float.NaN };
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
            for (var i = 0; i < floats.Length; i++)
            {
                CollectionAssert.AreEqual(BitConverter.GetBytes(floats[i]), BitConverter.GetBytes(settings.GetFloat("float" + i, 7)));
            }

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
                settings.Keep(answer);
            }

            Assert.AreEqual(take ? 130 : 90, settings.GetInt("size", 1));
            Assert.AreEqual(SaveStatus.Done, (await settings.SaveAsync()).Status);
            Assert.AreEqual(take ? 130 : 90, (await Open()).GetInt("size", 1));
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

        private Task<Settings> Open()
        {
            return Settings.OpenAsync(new Saves(server), "settings", old);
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

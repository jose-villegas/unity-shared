using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shared.Persistence.Tests
{
    /// <summary>With a folder of its own for the real one, as if the guard had just begun.</summary>
    public sealed class RealStoreTests
    {
        private string data;

        [SetUp]
        public void Refuse()
        {
            data = Path.Combine(Path.GetTempPath(), "persistence-" + Guid.NewGuid().ToString("N"));
            RealStoreAccess.Open();
            RealStore.Refuse(data);
        }

        [TearDown]
        public void Restore()
        {
            RealStoreAccess.Restore();
            if (Directory.Exists(data))
            {
                Directory.Delete(data, true);
            }
        }

        [Test]
        public void NothingOfTheRealStoreCanBeOpened()
        {
            AssertRefused(() => new FileBackend(data));
            AssertRefused(() => new FileBackend(Path.Combine(data, "saves")));
            AssertRefused(() => new FileBackend(Path.Combine(data, "a", "..", "saves").ToUpperInvariant()));
            AssertRefused(() => new PlayerPrefsBackend("a."));
            AssertRefused(() => new PlayerPrefsKeys().Has("a"));
            AssertRefused(() => new PlayerPrefsKeys().GetInt("a", 1));
            AssertRefused(() => new PlayerPrefsKeys().GetFloat("a", 1));
            AssertRefused(() => new PlayerPrefsKeys().GetString("a", ""));
            Assert.IsFalse(Directory.Exists(data));
        }

        [Test]
        public void OtherFoldersAndMemoryStayOpen()
        {
            Assert.DoesNotThrow(() => new FileBackend(data + "-else"));
            Assert.DoesNotThrow(() => new FileBackend(Path.GetTempPath()));
            Assert.IsTrue(new Saves(new MemoryBackend()).ListAsync("").IsCompleted);
        }

        // Saves turns what a backend throws into an answer, so only the logged error fails such a test.
        [Test]
        public async Task WhatWasOpenedBeforeIsRefusedToo()
        {
            RealStore.Allow();
            var files = new FileBackend(data);
            var prefs = new PlayerPrefsBackend("Shared.Persistence.Tests.Never.");
            RealStore.Refuse(data);

            foreach (var backend in new ISaveBackend[] { files, prefs })
            {
                AssertRefused(() => backend.ReadAsync("fleet", false));
                AssertRefused(() => backend.WriteAsync("fleet", new byte[1], null));
                AssertRefused(() => backend.DeleteAsync("fleet", null));
                AssertRefused(() => backend.ListAsync(""));
                ExpectLog();
                Assert.AreEqual(SaveStatus.Failed, (await new Saves(backend).ListAsync("")).Status);
            }

            Assert.IsFalse(Directory.Exists(data));
        }

        private static void AssertRefused(TestDelegate reach)
        {
            ExpectLog();
            Assert.That(reach, Throws.InvalidOperationException.With.Message.Contains("A test reached the real"));
        }

        private static void ExpectLog()
        {
            LogAssert.Expect(LogType.Error, new Regex("A test reached the real"));
        }
    }
}

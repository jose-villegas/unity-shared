using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Shared.Cheats.Tests
{
    public sealed class RegistryTests
    {
        [Test]
        public void ASceneOwnsItsRowsAndDuplicateBatchesAddNothing()
        {
            using var entries = new MenuEntries();
            var live = Button("id");
            using var scene = entries.Register(new[] { live });
            Assert.Throws<ArgumentException>(() => entries.Register(new[] { Button("added"), Button("id") }));
            Assert.Throws<ArgumentException>(() => entries.Register(new[] { Button("dup"), Button("dup") }));
            CollectionAssert.AreEqual(new[] { live }, entries.Items);
            scene.Dispose();
            using var next = entries.Register(new[] { Button("id") });
            scene.Dispose();
            Assert.AreEqual(1, entries.Items.Count);
            Assert.IsFalse(entries.Contains(live));
            entries.Dispose();
            Assert.Throws<ObjectDisposedException>(() => entries.Register(new[] { live }));
        }

        [Test]
        public void SearchAndASingleTagIntersectAndIgnoreCase()
        {
            using var entries = new MenuEntries();
            entries.Register(new[]
            {
                Button("Start test", "mission", "setup"), Button("Restart", "setup"),
                Button("Pause", "Mission")
            });
            CollectionAssert.AreEqual(new[] { "mission", "setup" }, entries.Tags);
            CollectionAssert.AreEqual(new[] { "Start test" }, entries.Filter("stArt", "MISSION").Select(r => r.Name));
            Assert.AreEqual(2, entries.Filter("start", "").Count());
            Assert.AreEqual(2, entries.Filter("", "SETUP").Count());
        }

        [Test]
        public void StarsCanPrecedeTheirSceneWithoutKeepingItsGettersAlive()
        {
            using var entries = new MenuEntries();
            var ids = new[] { "value", "star" };
            entries.RestoreStars(ids);
            ids[0] = "changed";
            Assert.IsFalse(entries.HasChips);
            var item = Diagnostic.Reading("value", "Tools", "Load", () => "1");
            var scene = entries.Register(new[] { item, Button("star") });
            Assert.IsTrue(entries.HasChips);
            entries.ToggleStar(item);
            Assert.IsFalse(entries.HasChips);
            entries.ToggleStar(item);
            scene.Dispose();
            Assert.IsFalse(entries.HasChips);
            entries.Register(new[] { Diagnostic.Reading("value", "Tools", "Renamed", () => "2") });
            Assert.IsTrue(entries.HasChips);
            CollectionAssert.AreEquivalent(new[] { "star", "value" }, entries.ExportStars());
            using var fresh = new MenuEntries();
            Assert.IsEmpty(fresh.ExportStars());
        }

        [Test]
        public void ActionsCanRemoveTheirOwnSceneWithoutRunningAStaleSetter()
        {
            var used = 0;
            var value = 2;
            using var bindings = new Bindings(Assert.Fail, () => used++);
            bindings.Change(() => value, next => value = next, 2);
            Assert.AreEqual(0, used);
            bindings.Change(() => value, next => value = next, 3);
            bindings.Run(bindings.Dispose);
            bindings.Change(() => value, next => value = next, 4);
            Assert.AreEqual(3, value);
            Assert.AreEqual(2, used);
        }

        [Test]
        public void OneBrokenReadingDoesNotStopOthersOrFloodTheConsole()
        {
            var errors = 0;
            var reads = 0;
            using var bindings = new Bindings(_ => errors++, null);
            bindings.Watch(() => throw new InvalidOperationException());
            bindings.Watch(() => reads++);
            bindings.Refresh();
            bindings.Refresh();
            Assert.AreEqual(1, errors);
            Assert.AreEqual(2, reads);
        }

        [Test]
        public void LogIsBoundedAndSortsErrorsFirstThenNewestFirst()
        {
            var log = new MenuLog();
            log.Receive("gone", "", LogType.Assert);
            for (var i = 0; i < 100; i++)
            {
                log.Receive("line", "", LogType.Log);
            }
            log.Receive("failure", "trace", LogType.Exception);
            log.Receive("warning", "", LogType.Warning);
            log.Receive("assertion", "", LogType.Assert);
            log.Receive("last", null, LogType.Log);
            var messages = log.Recent().ToArray();
            Assert.AreEqual(100, messages.Length);
            CollectionAssert.AreEqual(new[] { "assertion", "failure\ntrace", "last", "warning" },
                messages.Take(4).Select(m => m.Details));
            Assert.IsFalse(messages.Any(m => m.Text == "gone"));
        }

        private static CheatRow Button(string name, params string[] tags) =>
            new CheatRow(name, "Tools", name, tags).Button(() => { });
    }
}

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
        public void TheScreenEnteredLastComesFirstAndLeavingItBringsBackTheOneBelow()
        {
            using var entries = new MenuEntries();
            var changes = 0;
            entries.Changed += () => changes++;
            var general = Button("general");
            var map = Button("map", "Map");
            var load = Diagnostic.Reading("load", "Tools", "Load", () => "1");
            entries.Register(new[] { general });
            Assert.IsNull(entries.Context);
            Assert.AreEqual(0, entries.Local);
            var below = entries.Register(new[] { map, load }, "Map");
            CollectionAssert.AreEqual(new[] { map, load, general }, entries.Items);
            entries.ToggleStar(load);
            Assert.IsTrue(entries.HasChips);

            var above = entries.Register(new[] { Button("shop") }, "Shop");
            Assert.AreEqual("Shop", entries.Context);
            CollectionAssert.AreEqual(new[] { "shop", "general" }, entries.Items.Select(item => item.Id));
            Assert.IsFalse(entries.HasChips, "Another screen's reading is no chip here");
            CollectionAssert.AreEqual(new[] { "load" }, entries.ExportStars());
            CollectionAssert.IsEmpty(entries.Tags);
            Assert.IsFalse(entries.Contains(map));
            Assert.Throws<ArgumentException>(() => entries.Register(new[] { Button("map") }));

            above.Dispose();
            Assert.AreEqual("Map", entries.Context);
            Assert.IsTrue(entries.HasChips);
            Assert.IsTrue(entries.IsLocal(map));
            Assert.IsFalse(entries.IsLocal(general));

            using var next = entries.Register(new[] { Button("shop") }, "Shop");
            changes = 0;
            below.Dispose();
            Assert.AreEqual(0, changes, "A covered screen leaves unseen");
            Assert.AreEqual("Shop", entries.Context);
            next.Dispose();
            Assert.IsNull(entries.Context);
            CollectionAssert.AreEqual(new[] { general }, entries.Items);
        }

        [Test]
        public void EntriesEnteredUnderOneNameAreShownTogether()
        {
            using var entries = new MenuEntries();
            var old = entries.Register(new[] { Button("one") }, "Map");
            // The same IDs are refused until the earlier handle is disposed. The earlier entries stay.
            Assert.Throws<ArgumentException>(() => entries.Register(new[] { Button("one") }, "Map"));
            Assert.AreEqual(1, entries.Local);
            var more = entries.Register(new[] { Button("two") }, "Map");
            CollectionAssert.AreEqual(new[] { "one", "two" }, entries.Items.Select(item => item.Id));
            old.Dispose();
            using var again = entries.Register(new[] { Button("one") }, "Map");
            CollectionAssert.AreEqual(new[] { "two", "one" }, entries.Items.Select(item => item.Id));
            // A screen can have nothing of its own.
            using var empty = entries.Register(Array.Empty<MenuEntry>(), "Map");
            again.Dispose();
            more.Dispose();
            Assert.AreEqual("Map", entries.Context);
            Assert.AreEqual(0, entries.Local);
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
            bindings.Watch(() => throw new ArgumentException());
            bindings.Watch(() => reads++);
            bindings.Refresh();
            bindings.Refresh();
            Assert.AreEqual(2, errors);
            Assert.AreEqual(2, reads);
        }

        [Test]
        public void RepeatedReadErrorsDoNotSilenceActionsOrWrites()
        {
            var errors = new System.Collections.Generic.List<string>();
            using var bindings = new Bindings(errors.Add, null);
            bindings.Watch(() => throw new InvalidOperationException("read"));
            for (var i = 0; i < 2; i++)
            {
                bindings.Refresh();
                bindings.Run(() => throw new InvalidOperationException("action"));
                bindings.Change(() => 0, _ => throw new InvalidOperationException("write"), 1);
            }
            Assert.AreEqual(5, errors.Count);
            StringAssert.Contains("action", errors[3]);
            StringAssert.Contains("write", errors[4]);
        }

        [Test]
        public void AFlatGraphStopsRequestingRepaintsUntilTheNextChange()
        {
            var history = new FrameHistory();
            for (var i = 0; i < 80; i++)
            {
                history.Sample(0.02f);
            }
            var flat = history.Revision;
            history.Sample(0.02f);
            Assert.AreEqual(flat, history.Revision);
            history.Sample(0.04f);
            Assert.Greater(history.Revision, flat);
        }

        [Test]
        public void LongLogEntriesMarkBothTruncations()
        {
            var log = new MenuLog();
            var giant = new string('a', 100000);
            log.Receive(giant, giant, LogType.Exception);
            var message = log.Recent().Single();
            Assert.LessOrEqual(message.Text.Length, 4096);
            Assert.LessOrEqual(message.Trace.Length, 16384);
            StringAssert.EndsWith("[truncated]", message.Text);
            StringAssert.EndsWith("[truncated]", message.Trace);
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

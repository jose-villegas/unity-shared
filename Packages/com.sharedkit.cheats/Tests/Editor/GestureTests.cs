using System;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Scripting;

namespace Shared.Cheats.Tests
{
    public sealed class GestureTests
    {
#if ENABLE_INPUT_SYSTEM && CHEATS_INPUT_PACKAGE
        [Test]
        public void InputAdapterIsALinkerRootEvenWhenTheGameNeverReferencesIt()
        {
            var adapter = System.Type.GetType("Shared.Cheats.MenuDevices, Shared.Cheats.InputSystem", true);
            Assert.IsTrue(adapter.Assembly.IsDefined(typeof(AlwaysLinkAssemblyAttribute), false),
                "IL2CPP can strip the adapter even when RuntimeInitializeOnLoads lists its callback.");
        }

        [Test, Explicit("Set CHEATS_CHECKED_APK to a Checked ARM64 IL2CPP build with the Input System enabled.")]
        public void CheckedPlayerContainsInputAdapter()
        {
            var path = Environment.GetEnvironmentVariable("CHEATS_CHECKED_APK");
            Assert.IsNotEmpty(path);
            using var apk = ZipFile.OpenRead(path);
            var metadata = apk.Entries.Single(entry => entry.FullName.EndsWith("/global-metadata.dat", StringComparison.Ordinal));
            const string assembly = "Shared.Cheats.InputSystem.dll";
            AssertContains(metadata, assembly);
            AssertContains(metadata, "MenuDevices");
            AssertContains(apk.GetEntry("lib/arm64-v8a/libil2cpp.so"), assembly);
            AssertContains(apk.GetEntry("assets/bin/Data/RuntimeInitializeOnLoads.json"), "MenuDevices", false);
        }

        private static void AssertContains(ZipArchiveEntry entry, string name, bool terminated = true)
        {
            Assert.IsNotNull(entry, name);
            using var stream = entry.Open();
            var pattern = Encoding.ASCII.GetBytes(terminated ? name + "\0" : name);
            var buffer = new byte[65536];
            var kept = 0;
            int read;
            while ((read = stream.Read(buffer, kept, buffer.Length - kept)) > 0)
            {
                var bytes = buffer.AsSpan(0, kept + read);
                if (bytes.IndexOf(pattern) >= 0)
                {
                    return;
                }
                // Preserve matches spanning consecutive reads.
                kept = Math.Min(bytes.Length, pattern.Length - 1);
                bytes.Slice(bytes.Length - kept).CopyTo(buffer);
            }
            Assert.Fail($"{name} missing from {entry.FullName}");
        }
#endif

        [Test]
        public void AThirdFingerTogglesOnlyOnceEvenAlongsideTheKey()
        {
            var input = new MenuInput();
            Assert.IsFalse(input.Triggered(false, 2));
            Assert.IsTrue(input.Triggered(false, 3));
            Assert.IsTrue(input.SuppressTouches);
            Assert.IsFalse(input.Triggered(false, 4));
            Assert.IsFalse(input.Triggered(false, 3));
            Assert.IsFalse(input.Triggered(false, 2));
            Assert.IsTrue(input.SuppressTouches);
            Assert.IsTrue(input.Triggered(true, 3));
            Assert.IsFalse(input.Triggered(false, 3));
            Assert.IsTrue(input.Triggered(true, 0));
            Assert.IsFalse(input.SuppressTouches);
        }

        [Test]
        public void LegacyTouchesNeedAnEmptyPollAfterInterruption()
        {
            var input = new MenuInput();
            input.Open();
            Assert.IsTrue(input.Triggered(false, 3));
            input.Close(10);
            input.Interrupt();
            Assert.IsFalse(input.Held);
            Assert.IsFalse(input.Triggered(false, 3));
            Assert.IsTrue(input.Triggered(true, 3));
            Assert.IsFalse(input.SuppressTouches);
            Assert.IsFalse(input.Triggered(false, 1));
            Assert.IsFalse(input.Triggered(false, 3));
            Assert.IsFalse(input.Triggered(false, 0));
            Assert.IsTrue(input.Triggered(false, 3));
            Assert.IsFalse(input.Triggered(false, 3));
        }

        [Test]
        public void ClosingChordKeepsTheHoldThroughTheLastLiftAndTwoMoreFrames()
        {
            var input = new MenuInput();
            var releases = 0;
            input.Closed += () => releases++;
            input.Open();
            Assert.IsTrue(input.Triggered(false, 3));
            input.Close(20);
            foreach (var fingers in new[] { 3, 2, 1, 0 })
            {
                Assert.IsFalse(input.Triggered(false, fingers));
                input.Advance(30 - fingers);
                Assert.AreEqual(0, releases);
            }
            input.Advance(31);
            Assert.AreEqual(0, releases);
            input.Advance(32);
            Assert.AreEqual(1, releases);
            input.Open();
            input.Triggered(false, 3);
            input.Close(33);
            input.Release();
            Assert.AreEqual(2, releases);
        }

        [Test]
        public void RapidReopenCancelsResumeAndTeardownBalancesTheLastHold()
        {
            var input = new MenuInput();
            var balance = 0;
            input.Opened += () => balance++;
            input.Closed += () => balance--;
            input.Open();
            input.Close(30);
            Assert.IsFalse(input.IsOpen);
            input.Advance(31);
            Assert.AreEqual(1, balance);
            input.Open();
            input.Advance(32);
            Assert.AreEqual(1, balance);
            input.Close(33);
            input.Close(34);
            input.Advance(34);
            Assert.AreEqual(1, balance);
            input.Advance(35);
            Assert.AreEqual(0, balance);
            input.Open();
            input.Close(36);
            input.Release();
            input.Advance(39);
            Assert.AreEqual(0, balance);
        }

        [TestCase(1334, 750, 326, 130)]
        [TestCase(2074, 960, 360, 100)]
        [TestCase(750, 1334, 326, 130)]
        [TestCase(1080, 2340, 420, 115)]
        public void SheetKeepsTheGameInSightInsideTheSafeArea(int width, int height, int dpi, int percent)
        {
            var pixels = new Vector2(width, height);
            var safe = new Rect(9, 15, width - 18, height - 31);
            var layout = new MenuLayout(pixels, safe, dpi, 0, percent, 0.6f);
            Assert.AreEqual(16, layout.Safe.y * layout.Scale, 0.001f);
            Assert.AreEqual(layout.Safe.yMax, layout.Sheet.yMax, 0.001f);
            Assert.AreEqual(layout.Safe.xMax, layout.Sheet.xMax, 0.001f);
            Assert.GreaterOrEqual(MenuLayout.Target * layout.Scale * 160 / dpi, 48 * percent / 100f - 0.001f);
            Assert.AreEqual(width < height, layout.Portrait);
            if (layout.Portrait)
            {
                Assert.AreEqual(layout.Safe.height * 0.6f, layout.Sheet.height, 0.001f);
            }
            else
            {
                Assert.Less(layout.Sheet.width, layout.Safe.width * 0.52f);
            }
        }
    }
}

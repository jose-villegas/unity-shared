using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using Shared.Logging;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shared.Base.Tests
{
    public class PackageLogTests
    {
        private readonly List<(string Package, LogType Type, string Message)> _lines = new();
        private Action<string, LogType, string> _earlier;
        private PackageLog _log;

        [SetUp]
        public void SetUp()
        {
            _earlier = PackageLog.Write;
            _lines.Clear();
            _log = new PackageLog("Sound");
        }

        [TearDown]
        public void TearDown()
        {
            PackageLog.Write = _earlier;
        }

        [Test]
        public void ByDefault_EachLevelGoesToTheConsoleUnderThePackagesName()
        {
            // A project that runs these tests may have set a hook of its own before them.
            Assume.That(PackageLog.Write?.Method.DeclaringType, Is.EqualTo(typeof(PackageLog)));
            LogAssert.Expect(LogType.Log, "[Sound] started");
            LogAssert.Expect(LogType.Warning, "[Sound] a clip is missing");
            LogAssert.Expect(LogType.Error, "[Sound] a table is broken");

            LogEachLevel();

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AHook_GetsEachLevelInPlaceOfTheConsole()
        {
            PackageLog.Write = Keep;

            LogEachLevel();

            Assert.That(_lines, Is.EqualTo(new[]
            {
                ("Sound", LogType.Log, "started"),
                ("Sound", LogType.Warning, "a clip is missing"),
                ("Sound", LogType.Error, "a table is broken")
            }));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Null_DropsEachLevel()
        {
            PackageLog.Write = null;

            LogEachLevel();

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AHookSetAfterTheLogWasMade_IsUsed_AndSoIsALaterOne()
        {
            var later = new List<string>();

            PackageLog.Write = Keep;
            _log.Info("one");
            PackageLog.Write = (_, _, message) => later.Add(message);
            _log.Info("two");

            Assert.That(_lines, Is.EqualTo(new[] { ("Sound", LogType.Log, "one") }));
            Assert.That(later, Is.EqualTo(new[] { "two" }));
        }

        [Test]
        public void TwoPackages_KeepTheirOwnNames()
        {
            var other = new PackageLog("Ads");
            PackageLog.Write = Keep;

            _log.Warn("one");
            other.Warn("two");
            _log.Warn("three");

            Assert.That(_lines, Is.EqualTo(new[]
            {
                ("Sound", LogType.Warning, "one"),
                ("Ads", LogType.Warning, "two"),
                ("Sound", LogType.Warning, "three")
            }));
        }

        [TestCase(null)]
        [TestCase("")]
        public void APackageWithoutAName_IsRefused(string package)
        {
            Assert.Throws<ArgumentException>(() => new PackageLog(package));
        }

        [Test]
        public void WhatAHookThrows_ReachesTheCaller()
        {
            var problem = new InvalidOperationException("the disk is full");
            PackageLog.Write = (_, _, _) => throw problem;

            Assert.That(Assert.Throws<InvalidOperationException>(() => _log.Info("one")), Is.SameAs(problem));
            Assert.That(Assert.Throws<InvalidOperationException>(() => _log.Warn("two")), Is.SameAs(problem));
            Assert.That(Assert.Throws<InvalidOperationException>(() => _log.Error("three")), Is.SameAs(problem));
        }

        [Test]
        public void AHookThatLogsAgain_GetsBothLines()
        {
            var other = new PackageLog("Ads");
            PackageLog.Write = (package, type, message) =>
            {
                if (package == "Sound")
                {
                    other.Info("inner");
                }

                Keep(package, type, message);
            };

            _log.Warn("outer");

            Assert.That(_lines, Is.EqualTo(new[]
            {
                ("Ads", LogType.Log, "inner"),
                ("Sound", LogType.Warning, "outer")
            }));
        }

        [Test]
        public void AHookThatSetsAnother_EndsItsOwnLine_AndTheOtherGetsTheNext([Values] bool dropsTheRest)
        {
            var own = new List<string>();
            PackageLog.Write = (_, _, message) =>
            {
                PackageLog.Write = dropsTheRest ? null : Keep;
                own.Add(message);
            };

            _log.Info("one");
            _log.Info("two");

            Assert.That(own, Is.EqualTo(new[] { "one" }));
            Assert.That(_lines, Is.EqualTo(dropsTheRest
                ? Array.Empty<(string, LogType, string)>()
                : new[] { ("Sound", LogType.Log, "two") }));
        }

        [Test]
        public void AHook_IsCalledOnTheThreadThatLogs()
        {
            var called = 0;
            PackageLog.Write = (_, _, _) => called = Thread.CurrentThread.ManagedThreadId;
            var thread = new Thread(() => _log.Info("from another thread"));

            thread.Start();
            thread.Join();

            Assert.That(called, Is.EqualTo(thread.ManagedThreadId));
        }

        private void LogEachLevel()
        {
            _log.Info("started");
            _log.Warn("a clip is missing");
            _log.Error("a table is broken");
        }

        private void Keep(string package, LogType type, string message)
        {
            _lines.Add((package, type, message));
        }
    }
}

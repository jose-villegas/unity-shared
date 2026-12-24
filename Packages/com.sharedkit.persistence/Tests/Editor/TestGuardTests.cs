using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shared.Persistence.Tests
{
    public sealed class TestGuardTests
    {
        private const string Options = "Shared.Persistence.Tests.PlayModeOptions";

        // Forgotten by a reload of the scripts.
        private static bool sameScripts;

        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }

            if (SessionState.GetBool(Options + ".Kept", false))
            {
                EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool(Options + ".Enabled", false);
                EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)SessionState.GetInt(Options, 0);
                SessionState.EraseBool(Options + ".Kept");
            }
        }

        [Test]
        public void ARunRefusesTheRealSaves()
        {
            Assert.IsTrue(RealStore.IsRefused);
            Assert.That(() => new FileBackend(Path.Combine(Application.persistentDataPath, "saves")), RefusedAndLogged());
        }

        [Test]
        public void TheEndOfARunGivesThemBack()
        {
            Assert.IsTrue(TestGuard.KnowsWhenARunEnds, "The framework still says whether tests run");
            TestGuard.Watch(true, false);
            Assert.IsTrue(RealStore.IsRefused);
            TestGuard.Watch(false, true);
            Assert.IsTrue(RealStore.IsRefused, "The game may still save as Play Mode ends");
            try
            {
                TestGuard.Watch(false, false);
                Assert.IsFalse(RealStore.IsRefused);
            }
            finally
            {
                TestGuard.Begin();
            }

            Assert.IsTrue(RealStore.IsRefused);
        }

        [UnityTest]
        public IEnumerator AReloadOfTheScriptsDuringARunChangesNothing()
        {
            SessionState.SetBool(Options + ".Enabled", EditorSettings.enterPlayModeOptionsEnabled);
            SessionState.SetInt(Options, (int)EditorSettings.enterPlayModeOptions);
            SessionState.SetBool(Options + ".Kept", true);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.None;
            sameScripts = true;
            yield return new EnterPlayMode();
            Assert.IsFalse(sameScripts, "Play Mode reloaded the scripts");
            Assert.IsTrue(RealStore.IsRefused);
        }

        private static NUnit.Framework.Constraints.IResolveConstraint RefusedAndLogged()
        {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("A test reached the real"));
            return Throws.InvalidOperationException;
        }
    }
}

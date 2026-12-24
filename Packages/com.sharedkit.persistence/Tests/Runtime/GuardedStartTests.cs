using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shared.Persistence.PlayTests
{
    /// <summary>
    /// A game's own start runs before the framework says that a run has begun. Worth a run with each setting for
    /// entering Play Mode, with a reload of the scripts and without.
    /// </summary>
    public sealed class GuardedStartTests
    {
        private static readonly List<string> Starts = new();
        private static readonly List<string> InReach = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void First()
        {
            Look(nameof(RuntimeInitializeLoadType.SubsystemRegistration));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Usual()
        {
            Look(nameof(RuntimeInitializeLoadType.BeforeSceneLoad));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Last()
        {
            Look(nameof(RuntimeInitializeLoadType.AfterSceneLoad));
        }

        private static void Look(string when)
        {
            // Without a reload of the scripts this remembers the time before.
            if (when == nameof(RuntimeInitializeLoadType.SubsystemRegistration))
            {
                Starts.Clear();
                InReach.Clear();
            }

            Starts.Add(when);
            if (!RealStore.IsRefused)
            {
                InReach.Add(when);
            }
        }

        // A player has its own saves, and no guard.
        [UnityTest]
        [UnityPlatform(RuntimePlatform.WindowsEditor, RuntimePlatform.OSXEditor, RuntimePlatform.LinuxEditor)]
        public IEnumerator TheGamesStartCannotReachTheRealSaves()
        {
            Assume.That(Application.isPlaying, "Only a run in Play Mode tells.");
            yield return null;
            Assert.AreEqual(3, Starts.Count);
            CollectionAssert.IsEmpty(InReach);
            Assert.IsTrue(RealStore.IsRefused);
        }
    }
}

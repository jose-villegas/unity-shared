using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Shared.Persistence
{
    /// <summary>
    /// Refuses the <see cref="RealStore"/> from the start of a test run until its end, in every project that has the Test
    /// Framework.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class TestGuard : ICallbacks
    {
        // Outlives a reload of the scripts, which forgets the rest while the run goes on without starting again.
        private const string Active = "Shared.Persistence.TestGuard";

        // A cancelled run ends without a callback. The framework knows, but only tells itself; without this the guard
        // goes by the callbacks alone.
        private static readonly Func<bool> IsRunActive = FindIsRunActive();

        private static bool finished;

        internal static bool KnowsWhenARunEnds => IsRunActive != null;

        static TestGuard()
        {
            TestRunnerApi.RegisterTestCallback(new TestGuard(), int.MaxValue);
            EditorApplication.playModeStateChanged += BeginBeforeTheGame;
            if (SessionState.GetBool(Active, false))
            {
                Begin();
            }
        }

        public void RunStarted(ITestAdaptor testsToRun)
        {
            Begin();
        }

        // The framework still cleans up, and the game may save as Play Mode ends. Watch lifts the guard after that.
        public void RunFinished(ITestResultAdaptor result)
        {
            finished = true;
        }

        public void TestStarted(ITestAdaptor test)
        {
        }

        public void TestFinished(ITestResultAdaptor result)
        {
            if (!result.Test.IsSuite && !RealStore.IsRefused)
            {
                Debug.LogError($"{result.Test.FullName} left the real saves in reach of the tests after it.");
                Begin();
            }
        }

        // In Play Mode the framework says that a run has started only after the game's own start.
        private static void BeginBeforeTheGame(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode && IsRunActive?.Invoke() == true)
            {
                Begin();
            }
        }

        internal static void Watch(bool isRunning, bool isPlaying)
        {
            if (isRunning || isPlaying)
            {
                return;
            }

            EditorApplication.update -= WatchEachFrame;
            SessionState.EraseBool(Active);
            RealStore.Allow();
        }

        internal static void Begin()
        {
            finished = false;
            RealStore.Refuse(Application.persistentDataPath);
            SessionState.SetBool(Active, true);
            EditorApplication.update -= WatchEachFrame;
            EditorApplication.update += WatchEachFrame;
        }

        private static void WatchEachFrame()
        {
            Watch(IsRunActive?.Invoke() ?? !finished, EditorApplication.isPlayingOrWillChangePlaymode);
        }

        private static Func<bool> FindIsRunActive()
        {
            var method = typeof(TestRunnerApi).GetMethod("IsRunActive", BindingFlags.NonPublic | BindingFlags.Static);
            return method == null || method.ReturnType != typeof(bool) || method.GetParameters().Length > 0
                ? null
                : (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), method);
        }
    }
}

using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Shared.IntroVideo.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace Shared.IntroVideo.Tests
{
    internal class IntroVideoTests
    {
        private sealed class PacingIntro : IntroVideo
        {
            public bool HasFallback { get; set; }
            public bool CannotAssignFallback { get; set; }
            public int Fallbacks { get; private set; }
            public string PlayedUrl { get; private set; }
            public int Releases { get; private set; }
            public bool ReleasePending { get; set; }
            public bool ReleaseClaimed { get; set; }
            public int CancelledReleases { get; private set; }
            public int? RateAtEnd { get; private set; }

            protected override void Awake() { }
            protected override void Start() { }

            internal override void PlayVideo(VideoPlayer source)
            {
                PlayedUrl = source.url;
            }

            protected override void ReleasePlayback()
            {
                Releases++;
            }

            protected override bool PlaybackReleased => !ReleasePending;

            protected override void CancelPendingRelease()
            {
                CancelledReleases++;
                if (!ReleaseClaimed)
                {
                    ReleasePending = false;
                }
            }

            public void RecordEnd()
            {
                RateAtEnd = Application.targetFrameRate;
            }

            protected override bool TrySetFallbackSource(VideoPlayer source)
            {
                if (!HasFallback)
                {
                    return false;
                }
                Fallbacks++;
                if (CannotAssignFallback)
                {
                    throw new InvalidOperationException("Fallback URL could not be assigned.");
                }
                source.url = "baseline.mp4";
                return true;
            }
        }

        private const BindingFlags CallbackFlags = BindingFlags.Instance | BindingFlags.NonPublic;
        private Scene scene;

        // The test runner's own scene, which can't have another opened beside it while untitled; what a test builds
        // into it goes again after.
        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.GetActiveScene();
        }

        [TearDown]
        public void TearDown()
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return;
            }
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == IntroVideoLayout.Default.Name)
                {
                    Object.DestroyImmediate(root);
                }
            }
        }

        [Test]
        public void AVideo_PlaysOnceAnOpening_WithAClip_AndNotOnTheWeb()
        {
            Assert.That(IntroVideo.Plays(false, true, RuntimePlatform.Android), Is.True);
            Assert.That(IntroVideo.Plays(true, true, RuntimePlatform.Android), Is.False, "once an app opening");
            Assert.That(IntroVideo.Plays(false, false, RuntimePlatform.Android), Is.False, "nothing to play");
            Assert.That(IntroVideo.Plays(false, true, RuntimePlatform.WebGLPlayer), Is.False, "no clip plays from a web build");
        }

        [UnityTest]
        public IEnumerator PacingIsRestoredOnEveryExitWithoutNotifyingDuringTeardown()
        {
            yield return new EnterPlayMode();
            var originalRate = Application.targetFrameRate;
            var originalSync = QualitySettings.vSyncCount;
            var warn = IntroVideoLog.Warn;
            var playbackScene = SceneManager.CreateScene("Intro playback test");
            try
            {
                IntroVideoLog.Warn = _ => { };
                var exits = new[] { ("OnFinished", 0, 0), ("OnError", 60, 0), ("Update", 0, 3),
                    ("OnFinished", 60, 3), ("OnApplicationQuit", 0, 0), ("disabled", 0, 0), ("unloaded", 0, 0) };
                foreach (var (exit, gameRate, gameSync) in exits)
                {
                    Application.targetFrameRate = 47;
                    QualitySettings.vSyncCount = 2;
                    var (intro, player) = CreateIntro(playbackScene);
                    var ended = 0;
                    intro.Ended += () =>
                    {
                        ended++;
                        Assert.AreEqual(1, intro.Releases, exit);
                        Assert.AreEqual(gameRate == 0 ? 47 : gameRate, Application.targetFrameRate, exit);
                        Assert.AreEqual(gameSync == 0 ? 2 : gameSync, QualitySettings.vSyncCount, exit);
                    };
                    intro.BeginPlayback(120);
                    Assert.AreEqual(120, Application.targetFrameRate);
                    Assert.AreEqual(1, QualitySettings.vSyncCount);
                    if (gameRate != 0)
                    {
                        Application.targetFrameRate = gameRate;
                    }
                    if (gameSync != 0)
                    {
                        QualitySettings.vSyncCount = gameSync;
                    }

                    // Send the same callbacks without depending on a machine's video decoder in batch mode.
                    switch (exit)
                    {
                        case "disabled":
                            intro.enabled = false;
                            break;
                        case "unloaded":
                            yield return SceneManager.UnloadSceneAsync(playbackScene);
                            break;
                        case "OnError":
                            Send(intro, exit, player, "test error");
                            break;
                        case "Update":
                            typeof(IntroVideo).GetField("deadline", CallbackFlags).SetValue(intro, -1f);
                            Send(intro, exit);
                            break;
                        case "OnApplicationQuit":
                            Send(intro, exit);
                            break;
                        default:
                            Send(intro, exit, player);
                            break;
                    }
                    Assert.AreEqual(gameRate == 0 ? 47 : gameRate, Application.targetFrameRate, exit);
                    Assert.AreEqual(gameSync == 0 ? 2 : gameSync, QualitySettings.vSyncCount, exit);
                    Assert.AreEqual(exit is "disabled" or "unloaded" or "OnApplicationQuit" ? 0 : 1, ended, exit);
                    if (exit != "unloaded")
                    {
                        Assert.AreEqual(1, intro.Releases, exit);
                    }
                }
            }
            finally
            {
                Application.targetFrameRate = originalRate;
                QualitySettings.vSyncCount = originalSync;
                IntroVideoLog.Warn = warn;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HandoffWaitsForReleaseAndDisarmsAReleaseThatNeverArrives()
        {
            yield return new EnterPlayMode();
            var originalRate = Application.targetFrameRate;
            var originalSync = QualitySettings.vSyncCount;
            var warn = IntroVideoLog.Warn;
            try
            {
                foreach (var mode in new[] { "acknowledged", "queued", "claimed", "stalled" })
                {
                    var warnings = 0;
                    IntroVideoLog.Warn = message =>
                    {
                        StringAssert.Contains("one second", message);
                        warnings++;
                    };
                    Application.targetFrameRate = 47;
                    var (intro, player) = CreateIntro(SceneManager.GetActiveScene());
                    intro.ReleasePending = true;
                    intro.ReleaseClaimed = mode is "claimed" or "stalled";
                    intro.Ended += intro.RecordEnd;
                    intro.BeginPlayback(120);
                    var began = Time.realtimeSinceStartupAsDouble;
                    Send(intro, "OnFinished", player);
                    Assert.IsNull(intro.RateAtEnd);
                    Assert.AreEqual(120, Application.targetFrameRate);
                    if (mode == "acknowledged")
                    {
                        intro.ReleasePending = false;
                    }
                    if (intro.ReleaseClaimed)
                    {
                        yield return new WaitUntil(() => intro.CancelledReleases == 1, TimeSpan.FromSeconds(3),
                            () => Assert.Fail("Release did not reach the real-time deadline."));
                        Assert.GreaterOrEqual(Time.realtimeSinceStartupAsDouble - began, 0.25);
                        Assert.IsNull(intro.RateAtEnd);
                        Assert.AreEqual(120, Application.targetFrameRate);
                        if (mode == "claimed")
                        {
                            intro.ReleasePending = false;
                        }
                    }
                    yield return new WaitUntil(() => intro.RateAtEnd != null, TimeSpan.FromSeconds(3),
                        () => Assert.Fail("Playback did not hand off."));
                    Assert.AreEqual(47, intro.RateAtEnd);
                    Assert.AreEqual(mode == "acknowledged" ? 0 : 1, intro.CancelledReleases);
                    Assert.AreEqual(mode == "stalled" ? 1 : 0, warnings);
                    if (mode == "queued")
                    {
                        Assert.GreaterOrEqual(Time.realtimeSinceStartupAsDouble - began, 0.25);
                    }
                    if (mode == "stalled")
                    {
                        Assert.IsTrue(intro.ReleasePending, "A stalled clear must hand off without acknowledgement.");
                        Assert.GreaterOrEqual(Time.realtimeSinceStartupAsDouble - began, 1);
                    }
                }
            }
            finally
            {
                Application.targetFrameRate = originalRate;
                QualitySettings.vSyncCount = originalSync;
                IntroVideoLog.Warn = warn;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StartupErrorRetriesOnceWithinTheOriginalDeadline()
        {
            yield return new EnterPlayMode();
            var warn = IntroVideoLog.Warn;
            var originalRate = Application.targetFrameRate;
            var originalSync = QualitySettings.vSyncCount;
            try
            {
                IntroVideoLog.Warn = _ => { };
                var deadline = typeof(IntroVideo).GetField("deadline", CallbackFlags);
                foreach (var failure in new[] { "startup", "after picture", "assigning fallback" })
                {
                    var (intro, player) = CreateIntro(SceneManager.GetActiveScene());
                    intro.HasFallback = true;
                    intro.CannotAssignFallback = failure == "assigning fallback";
                    var ended = 0;
                    intro.Ended += () => ended++;
                    intro.BeginPlayback(120);
                    var originalDeadline = deadline.GetValue(intro);
                    if (failure == "after picture")
                    {
                        Send(intro, "OnFirstFrame", player, 0L);
                    }
                    Send(intro, "OnError", player, "first failure");
                    if (failure == "startup")
                    {
                        Assert.AreEqual(0, ended);
                        Assert.AreEqual(1, intro.Fallbacks);
                        Assert.AreEqual(originalDeadline, deadline.GetValue(intro));
                        Send(intro, "OnError", player, "another error from the old attempt");
                        Assert.AreEqual(0, ended);
                        Assert.IsNull(intro.PlayedUrl);
                        Send(intro, "Update");
                        StringAssert.EndsWith("baseline.mp4", intro.PlayedUrl);
                        Send(intro, "OnError", player, "fallback failure");
                    }
                    Assert.AreEqual(failure == "after picture" ? 0 : 1, intro.Fallbacks);
                    Assert.AreEqual(1, ended);
                    Assert.AreEqual(originalRate, Application.targetFrameRate);
                    Assert.AreEqual(originalSync, QualitySettings.vSyncCount);
                }
            }
            finally
            {
                IntroVideoLog.Warn = warn;
                Application.targetFrameRate = originalRate;
                QualitySettings.vSyncCount = originalSync;
            }
            yield return new ExitPlayMode();
        }

        private static (PacingIntro Intro, VideoPlayer Player) CreateIntro(Scene scene)
        {
            var root = new GameObject("Intro", typeof(VideoPlayer));
            SceneManager.MoveGameObjectToScene(root, scene);
            var player = root.GetComponent<VideoPlayer>();
            var screen = new GameObject("Screen", typeof(RawImage)).GetComponent<RawImage>();
            screen.transform.SetParent(root.transform, false);
            var intro = root.AddComponent<PacingIntro>();
            var fields = new SerializedObject(intro);
            fields.FindProperty("player").objectReferenceValue = player;
            fields.FindProperty("screen").objectReferenceValue = screen;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return (intro, player);
        }

        private static void Send(PacingIntro intro, string callback, params object[] args)
        {
            typeof(IntroVideo).GetMethod(callback, CallbackFlags).Invoke(intro, args);
        }

        [Test]
        public void Build_CoversTheScreen_WithTheVideoOnIt_WiredToTheView()
        {
            var layout = IntroVideoLayout.Default;
            layout.Background = Color.red;
            layout.SortingOrder = 1234;
            var intro = IntroVideoBuilder.Build<IntroVideo>(scene, null, layout);

            var canvas = intro.GetComponent<Canvas>();
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(canvas.sortingOrder, Is.EqualTo(1234));
            Assert.That(intro.GetComponent<GraphicRaycaster>(), Is.Not.Null, "it takes the taps under it");
            Assert.That(intro.transform.Find("Backdrop").GetComponent<Image>().color, Is.EqualTo(Color.red));

            var screen = intro.transform.Find("Screen").GetComponent<RawImage>();
            Assert.That(screen.enabled, Is.False, "hidden until the first frame");
            Assert.That(screen.GetComponent<AspectRatioFitter>().aspectRatio, Is.EqualTo(layout.Aspect));

            var player = intro.GetComponent<VideoPlayer>();
            Assert.That(player.playOnAwake, Is.False);
            Assert.That(player.isLooping, Is.False);
            Assert.That(player.renderMode, Is.EqualTo(VideoRenderMode.APIOnly));
            Assert.That(player.GetTargetAudioSource(0), Is.EqualTo(intro.Sound));

            var fields = new SerializedObject(intro);
            Assert.That(fields.FindProperty("player").objectReferenceValue, Is.EqualTo(player));
            Assert.That(fields.FindProperty("screen").objectReferenceValue, Is.EqualTo(screen));
        }

        [Test]
        public void Build_Again_ReplacesTheOneBuiltBefore()
        {
            IntroVideoBuilder.Build<IntroVideo>(scene, null, IntroVideoLayout.Default);
            IntroVideoBuilder.Build<IntroVideo>(scene, null, IntroVideoLayout.Default);

            var roots = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                roots += root.name == IntroVideoLayout.Default.Name ? 1 : 0;
            }

            Assert.That(roots, Is.EqualTo(1));
        }
    }
}

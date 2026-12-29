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

namespace Shared.IntroVideo.Tests
{
    internal class IntroVideoTests
    {
        private sealed class PacingIntro : IntroVideo
        {
            protected override void Awake() { }
            protected override void Start() { }
        }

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
        public IEnumerator PacingIsRestoredBeforeEndedOnEveryPlaybackExit()
        {
            yield return new EnterPlayMode();
            var originalRate = Application.targetFrameRate;
            var originalSync = QualitySettings.vSyncCount;
            var warn = IntroVideoLog.Warn;
            var playbackScene = SceneManager.CreateScene("Intro playback test");
            try
            {
                IntroVideoLog.Warn = _ => { };
                foreach (var exit in new[] { "OnFinished", "OnError", "Update", "disabled", "unloaded" })
                {
                    Application.targetFrameRate = 47;
                    QualitySettings.vSyncCount = 2;
                    var root = new GameObject("Intro", typeof(VideoPlayer));
                    SceneManager.MoveGameObjectToScene(root, playbackScene);
                    var player = root.GetComponent<VideoPlayer>();
                    var intro = root.AddComponent<PacingIntro>();
                    var fields = new SerializedObject(intro);
                    fields.FindProperty("player").objectReferenceValue = player;
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    var ended = 0;
                    intro.Ended += () =>
                    {
                        ended++;
                        Assert.AreEqual(47, Application.targetFrameRate, exit);
                        Assert.AreEqual(2, QualitySettings.vSyncCount, exit);
                    };
                    intro.BeginPlayback(120);
                    Assert.AreEqual(120, Application.targetFrameRate);
                    Assert.AreEqual(1, QualitySettings.vSyncCount);

                    // Send the same callbacks without depending on a machine's video decoder in batch mode.
                    const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    switch (exit)
                    {
                        case "disabled":
                            intro.enabled = false;
                            break;
                        case "unloaded":
                            yield return SceneManager.UnloadSceneAsync(playbackScene);
                            break;
                        case "OnError":
                            typeof(IntroVideo).GetMethod(exit, flags).Invoke(intro, new object[] { player, "test error" });
                            break;
                        case "Update":
                            typeof(IntroVideo).GetField("deadline", flags).SetValue(intro, -1f);
                            typeof(IntroVideo).GetMethod(exit, flags).Invoke(intro, null);
                            break;
                        default:
                            typeof(IntroVideo).GetMethod(exit, flags).Invoke(intro, new object[] { player });
                            break;
                    }
                    Assert.AreEqual(1, ended, exit);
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

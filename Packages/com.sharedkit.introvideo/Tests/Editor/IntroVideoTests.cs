using NUnit.Framework;
using Shared.IntroVideo.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Shared.IntroVideo.Tests
{
    internal class IntroVideoTests
    {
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

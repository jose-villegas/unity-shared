using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Baiyuandian.Editor;
using Shared.IntroVideo.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Shared.Baiyuandian.Tests
{
    public class StudioTests
    {
        [Test]
        public void LateCallbackCannotClearAnAbandonedVote()
        {
            var queued = new SurfaceVoteRelease();
            Assert.IsTrue(queued.Queue());
            Assert.IsFalse(queued.CanVote);
            Assert.IsTrue(queued.TryAbandon());
            Assert.IsFalse(queued.TryAbandon(), "Only one caller may report the abandonment.");
            Assert.IsTrue(queued.IsReleased);
            Assert.IsFalse(queued.TryClaim(), "The queued UI callback must no longer write zero.");
        }

        [Test]
        public void ClaimedSurfaceClearCannotBeAbandoned()
        {
            var claimed = new SurfaceVoteRelease();
            Assert.IsTrue(claimed.Queue());
            Assert.IsTrue(claimed.TryClaim());
            Assert.IsFalse(claimed.TryAbandon());
            Assert.IsFalse(claimed.IsReleased, "The native call still owns the handoff.");
            claimed.Complete();
            Assert.IsTrue(claimed.IsReleased);
        }

        [TestCase(60, 0, 120, 60, 60)]
        [TestCase(90, 0, 120, 90, 90)]
        [TestCase(120, 0, 120, 120, 120)]
        [TestCase(120, 0, 90, 90, 120)]
        [TestCase(120, 0, 60, 60, 120)]
        [TestCase(120, 90, 90, 90, 90)]
        [TestCase(90, 60, 60, 60, 60)]
        [TestCase(60, 120, 120, 120, 120)]
        [TestCase(144, 120, 120, 120, 120)]
        [TestCase(144, 0, 120, 120, 144)]
        [TestCase(165, 0, 120, 120, 165)]
        public void ChooseRates_FitsVideoToDisplayAndDecoder(
            int current, int alternative, int decoder, int video, int display)
        {
            var actual = BaiyuandianIntro.ChooseRates(current, new[] { alternative }, rate => rate <= decoder);
            Assert.AreEqual((video, display), actual);
        }

        [Test]
        public void StandaloneSceneUsesAnIsolatedPlayerAndIsRecognizedByTheBuild()
        {
            const string path = "Packages/com.sharedkit.baiyuandian/Runtime/Studio.unity";
            Assert.IsTrue(StudioBuilder.UsesIntro(path));
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var roots = scene.GetRootGameObjects();
                var intro = roots.Select(root => root.GetComponent<StudioIntro>()).Single(view => view != null);
                var camera = roots.Select(root => root.GetComponent<Camera>()).Single(view => view != null);
                Assert.AreEqual(0, camera.cullingMask);
                Assert.IsFalse(camera.allowHDR || camera.allowMSAA);
                Assert.IsNotNull(intro.GetComponent<AudioListener>());
                Assert.AreSame(intro.Sound, intro.GetComponent<VideoPlayer>().GetTargetAudioSource(0));
                Assert.IsFalse(intro.GetComponentInChildren<RawImage>().raycastTarget);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void BuildRecognizesAFirstSceneWithOnlyAGameSubclass()
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/IntroTest.unity");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            GameIntro intro = null;
            try
            {
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, path, true));
                Assert.IsFalse(StudioBuilder.UsesIntro(path));
                var layout = IntroVideoLayout.Default;
                layout.Name = System.Guid.NewGuid().ToString();
                intro = IntroVideoBuilder.Build<GameIntro>(scene, null, layout);
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, path, true));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                Assert.IsTrue(StudioBuilder.UsesIntro(path));
            }
            finally
            {
                if (intro != null)
                {
                    UnityEngine.Object.DestroyImmediate(intro.gameObject);
                }
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void FailedBakeIsDiscardedAndUnchangedInputUsesTheVerifiedVideo()
        {
            var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            var path = Path.Combine(root, "preview.mp4");
            var renders = 0;
            void Render(string work)
            {
                renders++;
                File.WriteAllText(Path.Combine(work, BaiyuandianIntro.FileName), "complete");
            }
            try
            {
                Assert.Throws<IOException>(() => StudioBake.EnsureVideo(path, work =>
                {
                    Render(work);
                    throw new IOException("interrupted");
                }));
                Assert.IsFalse(File.Exists(path));
                Assert.IsEmpty(Directory.GetDirectories(root));
                Assert.AreEqual(path, StudioBake.EnsureVideo(path, Render));
                Assert.AreEqual(path, StudioBake.EnsureVideo(path, Render));
                Assert.AreEqual(2, renders);
                File.WriteAllText(path, "damaged!");
                StudioBake.EnsureVideo(path, Render);
                Assert.AreEqual(3, renders);
                Assert.AreEqual("complete", File.ReadAllText(path));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Test]
        public void CacheTracksNamesContentsAndBakerAcrossRoots()
        {
            var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                var source = Path.Combine(root, "first");
                Directory.CreateDirectory(source);
                var baker = Path.Combine(root, "bake.js");
                File.WriteAllText(baker, "baker");
                File.WriteAllText(Path.Combine(source, "logo.wav"), "sound");
                var initial = StudioBake.Fingerprint(source, baker);
                var moved = Path.Combine(root, "moved");
                Directory.Move(source, moved);
                Assert.AreEqual(initial, StudioBake.Fingerprint(moved, baker));
                File.Move(Path.Combine(moved, "logo.wav"), Path.Combine(moved, "other.wav"));
                var renamed = StudioBake.Fingerprint(moved, baker);
                Assert.AreNotEqual(initial, renamed);
                File.WriteAllText(Path.Combine(moved, "other.wav"), "voice");
                var changed = StudioBake.Fingerprint(moved, baker);
                Assert.AreNotEqual(renamed, changed);
                File.WriteAllText(baker, "new baker");
                Assert.AreNotEqual(changed, StudioBake.Fingerprint(moved, baker));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Test]
        public void BuilderReplacesTheIntroWithoutAProjectClip()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                StudioBuilder.Build(scene);
                var intro = StudioBuilder.Build(scene);
                Assert.AreEqual(1, scene.rootCount);
                Assert.IsNull(intro.GetComponent<VideoPlayer>().clip);
                Assert.AreEqual(16f / 9f, intro.GetComponentInChildren<AspectRatioFitter>().aspectRatio);
                Assert.AreSame(intro.Sound, intro.GetComponent<VideoPlayer>().GetTargetAudioSource(0));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [UnityTest]
        public IEnumerator StandaloneSceneFinishesAfterDecoderError()
        {
            yield return new EnterPlayMode();
            AssertTerminalHandoff("OnError");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StandaloneSceneFinishesAfterTimeout()
        {
            yield return new EnterPlayMode();
            AssertTerminalHandoff("Update");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StandaloneSceneFinishesWhenDisabledDuringPreparation()
        {
            yield return new EnterPlayMode();
            AssertTerminalHandoff("OnDisable");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StandaloneSceneFinishesWhenTheSourceThrows()
        {
            yield return new EnterPlayMode();
            AssertUnavailableSource();
            yield return new ExitPlayMode();
        }

        private static void AssertUnavailableSource()
        {
            var preview = BaiyuandianIntro.EditorPreview;
            var warn = Shared.IntroVideo.IntroVideoLog.Warn;
            var root = new GameObject("Studio source test", typeof(RectTransform));
            root.SetActive(false);
            try
            {
                var screen = new GameObject("Screen", typeof(RawImage));
                screen.transform.SetParent(root.transform, false);
                var player = root.AddComponent<VideoPlayer>();
                var intro = root.AddComponent<StudioIntro>();
                var settings = new SerializedObject(intro);
                settings.FindProperty("player").objectReferenceValue = player;
                settings.ApplyModifiedPropertiesWithoutUndo();
                string problem = null;
                Shared.IntroVideo.IntroVideoLog.Warn = message => problem = message;
                BaiyuandianIntro.EditorPreview = () => throw new System.IO.IOException("test source error");

                root.SetActive(true);

                Assert.IsTrue(StudioOpening.Finished);
                Assert.IsFalse(root.activeSelf);
                StringAssert.Contains("test source error", problem);
            }
            finally
            {
                BaiyuandianIntro.EditorPreview = preview;
                Shared.IntroVideo.IntroVideoLog.Warn = warn;
                if (root != null) { Object.DestroyImmediate(root); }
            }
        }

        private static void AssertTerminalHandoff(string callback)
        {
            var introType = typeof(Shared.IntroVideo.IntroVideo);
            const BindingFlags callbacks = BindingFlags.Instance | BindingFlags.NonPublic;
            var previousRate = Application.targetFrameRate;
            var previousSync = QualitySettings.vSyncCount;
            var warn = Shared.IntroVideo.IntroVideoLog.Warn;
            var root = new GameObject("Studio failure test");
            root.SetActive(false);
            var notifications = 0;
            var ended = 0;
            void Finished()
            {
                notifications++;
                Assert.IsTrue(StudioOpening.Finished);
                Assert.AreEqual(previousRate, Application.targetFrameRate);
                Assert.AreEqual(previousSync, QualitySettings.vSyncCount);
            }

            try
            {
                Shared.IntroVideo.IntroVideoLog.Warn = _ => { };
                var player = root.AddComponent<VideoPlayer>();
                var intro = root.AddComponent<StudioIntro>();
                var settings = new SerializedObject(intro);
                settings.FindProperty("player").objectReferenceValue = player;
                settings.ApplyModifiedPropertiesWithoutUndo();
                StudioOpening.FinishedChanged += Finished;
                intro.Ended += () => ended++;
                Assert.IsFalse(StudioOpening.Finished);
                if (callback == "OnDisable")
                {
                    // This is the preparation state in Awake, before Start claims pacing or requests Play.
                    introType.GetMethod("WatchPlayback", callbacks).Invoke(intro, null);
                }
                else
                {
                    introType.GetMethod("BeginPlayback", callbacks).Invoke(intro, new object[] { 120 });
                    Assert.AreEqual(120, Application.targetFrameRate);
                }
                if (callback == "Update")
                {
                    introType.GetField("deadline", callbacks).SetValue(intro, -1f);
                }
                var arguments = callback == "OnError" ? new object[] { player, "test decoder error" } : null;
                introType.GetMethod(callback, callbacks).Invoke(intro, arguments);

                Assert.IsTrue(StudioOpening.Finished);
                Assert.AreEqual(1, notifications);
                Assert.AreEqual(callback == "OnDisable" ? 0 : 1, ended);
                introType.GetMethod("OnFinished", callbacks).Invoke(intro, new object[] { player });
                Assert.AreEqual(1, notifications, "A later native callback must not signal another handoff.");
            }
            finally
            {
                StudioOpening.FinishedChanged -= Finished;
                Application.targetFrameRate = previousRate;
                QualitySettings.vSyncCount = previousSync;
                Shared.IntroVideo.IntroVideoLog.Warn = warn;
                if (root != null) { Object.DestroyImmediate(root); }
            }
        }

        [UnityTest]
        public IEnumerator LandscapeScalesThePictureOnEnableAndRotation()
        {
            yield return new EnterPlayMode();
            var preview = BaiyuandianIntro.EditorPreview;
            var root = new GameObject("Intro", typeof(RectTransform));
            root.SetActive(false);
            try
            {
                var bounds = (RectTransform)root.transform;
                bounds.sizeDelta = new Vector2(1920, 1080);
                var picture = new GameObject("Screen", typeof(RawImage)).GetComponent<RectTransform>();
                picture.SetParent(bounds, false);
                var intro = root.AddComponent<BaiyuandianIntro>();
                var fields = new SerializedObject(intro);
                fields.FindProperty("player").objectReferenceValue = root.AddComponent<VideoPlayer>();
                fields.ApplyModifiedPropertiesWithoutUndo();
                // Exercise Awake and OnEnable; destroy before Start requests the decoder.
                BaiyuandianIntro.EditorPreview = () => Path.GetFullPath("preview.mp4");
                root.SetActive(true);
                Assert.AreEqual(Vector3.one * 0.5f, picture.localScale);
                Assert.AreEqual(Vector3.one, bounds.localScale);
                Assert.AreEqual(Vector2.one * 0.5f, picture.pivot);
                bounds.sizeDelta = new Vector2(1080, 1920);
                Assert.AreEqual(Vector3.one, picture.localScale);
            }
            finally
            {
                BaiyuandianIntro.EditorPreview = preview;
                Object.DestroyImmediate(root);
            }
            yield return new ExitPlayMode();
        }
    }
}

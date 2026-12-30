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
using UnityEngine.SceneManagement;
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
            const string empty = "Packages/com.sharedkit.baiyuandian/Tests/Editor/EmptyIntroFixture.unity";
            const string subclass = "Packages/com.sharedkit.baiyuandian/Tests/Editor/GameIntroFixture.unity";
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(empty));
            Assert.IsFalse(StudioBuilder.UsesIntro(empty));
            Assert.IsTrue(StudioBuilder.UsesIntro(subclass));
        }

        [Test]
        public void IntroVideoBuilderWiresTheGameSubclassInItsScene()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var intro = IntroVideoBuilder.Build<GameIntro>(scene, null, IntroVideoLayout.Default);
                Assert.AreSame(intro, scene.GetRootGameObjects().Single().GetComponent<GameIntro>());
                var player = intro.GetComponent<VideoPlayer>();
                var screen = intro.GetComponentInChildren<RawImage>();
                var fields = new SerializedObject(intro);
                Assert.AreSame(player, fields.FindProperty("player").objectReferenceValue);
                Assert.AreSame(screen, fields.FindProperty("screen").objectReferenceValue);
                Assert.AreSame(intro.Sound, player.GetTargetAudioSource(0));
                Assert.IsFalse(screen.enabled);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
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

        private sealed class HoldingStudio : StudioIntro
        {
            public bool ThrowOnHold { get; set; }
            protected override void Awake() { }
            protected override void Start() { }

            protected override bool HoldPicture(VideoPlayer source)
            {
                if (ThrowOnHold)
                {
                    throw new System.InvalidOperationException("test hold failure");
                }
                return base.HoldPicture(source);
            }
        }

        [UnityTest]
        public IEnumerator HoldsThroughTheFirstSingleSceneFrame()
        {
            yield return new EnterPlayMode();
            yield return CheckSceneFrame(LoadSceneMode.Single);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HoldsThroughTheFirstAdditiveSceneFrame()
        {
            yield return new EnterPlayMode();
            yield return CheckSceneFrame(LoadSceneMode.Additive);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator RemovesTheHeldPictureWhenNoSceneLoads()
        {
            yield return new EnterPlayMode();
            yield return CheckHoldDeadline();
            yield return new ExitPlayMode();
        }

        private static IEnumerator CheckHoldDeadline()
        {
            var intro = CreateHoldingStudio(out var texture);
            LogAssert.Expect(LogType.Warning, $"Baiyuandian intro: held picture reached its {StudioIntro.MaxPictureHoldSeconds:0}-second limit; removing it.");
            EndPlayback(intro);
            Assert.IsTrue(StudioOpening.Finished);
            Assert.IsTrue(intro.GetComponent<Canvas>().enabled);
            yield return new WaitUntil(() => intro == null && texture == null,
                System.TimeSpan.FromSeconds(StudioIntro.MaxPictureHoldSeconds + 2),
                () => Assert.Fail("The held view or texture outlived its deadline."));
            Assert.IsTrue(intro == null && texture == null);
        }

        [UnityTest]
        public IEnumerator HoldFailureStillFinishesExactlyOnce()
        {
            yield return new EnterPlayMode();
            yield return CheckHoldFailure();
            yield return new ExitPlayMode();
        }

        private static IEnumerator CheckHoldFailure()
        {
            var intro = CreateHoldingStudio(out var texture);
            intro.ThrowOnHold = true;
            var notifications = 0;
            void Finished() => notifications++;
            StudioOpening.FinishedChanged += Finished;
            var warn = Shared.IntroVideo.IntroVideoLog.Warn;
            string warning = null;
            try
            {
                Shared.IntroVideo.IntroVideoLog.Warn = message => warning = message;
                EndPlayback(intro);
                EndPlayback(intro);
                Assert.IsTrue(StudioOpening.Finished);
                Assert.AreEqual(1, notifications);
                StringAssert.Contains("test hold failure", warning);
                yield return new WaitUntil(() => intro == null && texture == null, System.TimeSpan.FromSeconds(2),
                    () => Assert.Fail("The failed hold left its view or texture alive."));
                Assert.IsTrue(intro == null && texture == null);
            }
            finally
            {
                StudioOpening.FinishedChanged -= Finished;
                Shared.IntroVideo.IntroVideoLog.Warn = warn;
            }
        }

        private static IEnumerator CheckSceneFrame(LoadSceneMode mode)
        {
            var intro = CreateHoldingStudio(out var texture);
            var canvas = intro.GetComponent<Canvas>();
            var image = intro.GetComponentInChildren<RawImage>();
            var boundary = new AwaitableCompletionSource();
            var waitingForFrameEnd = false;
            var completedFrame = false;
            // EndOfFrameAsync does not run in the batch Editor; explicitly advance its boundary.
            intro.EndOfSceneFrame = _ =>
            {
                waitingForFrameEnd = true;
                return boundary.Awaitable;
            };
            EndPlayback(intro);
            Assert.IsTrue(StudioOpening.Finished);
            Assert.IsTrue(canvas.enabled);
            Assert.AreEqual(7, canvas.sortingOrder);
            Assert.AreSame(texture, image.texture);
            var preview = BaiyuandianIntro.EditorPreview;
            try
            {
                BaiyuandianIntro.EditorPreview = null;
                var load = EditorSceneManager.LoadSceneAsyncInPlayMode(
                    "Packages/com.sharedkit.baiyuandian/Runtime/Studio.unity", new LoadSceneParameters(mode));
                Assert.IsNotNull(load);
                // Edit Mode does not wait for a yielded AsyncOperation. Observe the actual sceneLoaded path.
                yield return new WaitUntil(() => waitingForFrameEnd, System.TimeSpan.FromSeconds(4),
                    () => Assert.Fail($"{mode} load did not schedule retirement at the frame boundary."));
                Assert.IsTrue(canvas.enabled);
                Assert.AreEqual(short.MaxValue, canvas.sortingOrder);
                Assert.AreSame(texture, image.texture);
                completedFrame = true;
                boundary.SetResult();
                Assert.IsFalse(canvas.enabled, "Retirement disables the canvas before destroying it.");
                yield return new WaitUntil(() => intro == null && texture == null, System.TimeSpan.FromSeconds(2),
                    () => Assert.Fail("Scene handoff left its studio view or texture alive."));
                Assert.IsTrue(intro == null && texture == null);
            }
            finally
            {
                if (waitingForFrameEnd && !completedFrame)
                {
                    boundary.SetResult();
                }
                BaiyuandianIntro.EditorPreview = preview;
            }
        }

        private static HoldingStudio CreateHoldingStudio(out RenderTexture texture)
        {
            var root = new GameObject("Held studio test", typeof(Canvas), typeof(AudioListener), typeof(VideoPlayer));
            root.GetComponent<Canvas>().sortingOrder = 7;
            root.GetComponent<AudioListener>().enabled = false;
            var image = new GameObject("Screen", typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(root.transform, false);
            var intro = root.AddComponent<HoldingStudio>();
            texture = new RenderTexture(16, 16, 0);
            Assert.IsTrue(texture.Create());
            image.texture = texture;
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(StudioIntro).GetField("picture", fields).SetValue(intro, texture);
            typeof(Shared.IntroVideo.IntroVideo).GetField("firstFrame", fields).SetValue(intro, true);
            typeof(Shared.IntroVideo.IntroVideo).GetField("player", fields).SetValue(intro, root.GetComponent<VideoPlayer>());
            return intro;
        }

        private static void EndPlayback(StudioIntro intro)
        {
            typeof(Shared.IntroVideo.IntroVideo).GetMethod("OnFinished", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(intro, new object[] { intro.GetComponent<VideoPlayer>() });
        }

        private sealed class LayoutIntro : BaiyuandianIntro
        {
            // Exercise the real OnEnable and resize handlers without the app-wide once-only playback gate.
            protected override void Awake() { }
            protected override void Start() { }
        }

        [UnityTest]
        public IEnumerator LandscapeScalesThePictureOnEnableAndRotation()
        {
            yield return new EnterPlayMode();
            var root = new GameObject("Intro", typeof(RectTransform));
            root.SetActive(false);
            try
            {
                var bounds = (RectTransform)root.transform;
                bounds.sizeDelta = new Vector2(1920, 1080);
                var picture = new GameObject("Screen", typeof(RawImage)).GetComponent<RectTransform>();
                picture.SetParent(bounds, false);
                root.AddComponent<LayoutIntro>();
                root.SetActive(true);
                Assert.AreEqual(Vector3.one * 0.5f, picture.localScale);
                Assert.AreEqual(Vector3.one, bounds.localScale);
                Assert.AreEqual(Vector2.one * 0.5f, picture.pivot);
                bounds.sizeDelta = new Vector2(1080, 1920);
                Assert.AreEqual(Vector3.one, picture.localScale);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            yield return new ExitPlayMode();
        }
    }
}

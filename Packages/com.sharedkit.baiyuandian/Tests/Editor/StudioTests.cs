using System.IO;
using NUnit.Framework;
using Shared.Baiyuandian.Editor;
using UnityEditor.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Shared.Baiyuandian.Tests
{
    public class StudioTests
    {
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
    }
}

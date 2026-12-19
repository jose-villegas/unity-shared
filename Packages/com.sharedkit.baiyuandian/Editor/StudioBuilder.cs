using Shared.IntroVideo.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine.SceneManagement;

namespace Shared.Baiyuandian.Editor
{
    public sealed class StudioBuilder : BuildPlayerProcessor
    {
        [InitializeOnLoadMethod]
        private static void RegisterPreview()
        {
            BaiyuandianIntro.EditorPreview = () => StudioBake.Preview();
        }

        [MenuItem("Tools/Baiyuandian/Bake preview")]
        public static void BakePreview()
        {
            StudioBake.Video();
        }

        [MenuItem("Tools/Baiyuandian/Add intro to active scene")]
        private static void AddIntro()
        {
            Build(SceneManager.GetActiveScene());
        }

        public static BaiyuandianIntro Build(Scene scene)
        {
            var layout = IntroVideoLayout.Default;
            layout.Name = "Baiyuandian";
            layout.Aspect = 16f / 9f;
            return IntroVideoBuilder.Build<BaiyuandianIntro>(scene, null, layout);
        }

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var build = context.BuildPlayerOptions;
            if (build.target == BuildTarget.WebGL || build.scenes == null || build.scenes.Length == 0)
            {
                return;
            }
            const string script = "Packages/com.sharedkit.baiyuandian/Runtime/BaiyuandianIntro.cs";
            if (System.Array.IndexOf(AssetDatabase.GetDependencies(build.scenes[0]), script) < 0)
            {
                return;
            }
            context.AddAdditionalPathToStreamingAssets(StudioBake.Video(), BaiyuandianIntro.FileName);
        }
    }
}

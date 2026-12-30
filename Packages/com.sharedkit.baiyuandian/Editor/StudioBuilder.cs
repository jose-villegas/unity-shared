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
            if (!UsesIntro(build.scenes[0]))
            {
                return;
            }
            if (build.target == BuildTarget.Android && !PlayerSettings.Android.optimizedFramePacing)
            {
                UnityEngine.Debug.LogWarning("Baiyuandian: enable Optimized Frame Pacing in Android Player settings "
                    + "so the intro can request the display's high-refresh modes.");
            }
            foreach (var rate in BaiyuandianIntro.FrameRates)
            {
                context.AddAdditionalPathToStreamingAssets(StudioBake.Video(rate), BaiyuandianIntro.VideoFileName(rate));
            }
        }

        internal static bool UsesIntro(string scene)
        {
            // Games may subclass the view for mixer routing or benchmark skips.
            foreach (var path in AssetDatabase.GetDependencies(scene))
            {
                if (!path.EndsWith(".cs", System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (script != null && typeof(BaiyuandianIntro).IsAssignableFrom(script.GetClass()))
                {
                    return true;
                }
            }
            return false;
        }
    }
}

using System;
using System.IO;
using UnityEngine;
using UnityEngine.Video;

namespace Shared.Baiyuandian
{
    public class BaiyuandianIntro : IntroVideo.IntroVideo
    {
        public const string FileName = "Baiyuandian.mp4";

#if UNITY_EDITOR
        public static Func<string> EditorPreview { get; set; }
#endif

        protected override bool SetSource(VideoPlayer source)
        {
#if UNITY_EDITOR
            var path = EditorPreview?.Invoke();
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
#else
            var path = Application.streamingAssetsPath + "/" + FileName;
#endif
            source.source = VideoSource.Url;
            source.url = Path.IsPathRooted(path) ? new Uri(path).AbsoluteUri : path;
            return true;
        }
    }
}

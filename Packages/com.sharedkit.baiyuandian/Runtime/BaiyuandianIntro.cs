using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Shared.Baiyuandian
{
    public class BaiyuandianIntro : IntroVideo.IntroVideo
    {
        public const string FileName = "Baiyuandian.mp4";
        private const float LandscapeScale = 0.5f;
        private RectTransform picture;

#if UNITY_EDITOR
        public static Func<string> EditorPreview { get; set; }
#endif

        private void OnEnable()
        {
            picture = GetComponentInChildren<RawImage>().rectTransform;
            OnRectTransformDimensionsChange();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (picture == null)
            {
                return;
            }
            // Keep the backdrop and its input area full-screen on rotation.
            var size = ((RectTransform)transform).rect.size;
            picture.localScale = Vector3.one * (size.x > size.y ? LandscapeScale : 1f);
        }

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

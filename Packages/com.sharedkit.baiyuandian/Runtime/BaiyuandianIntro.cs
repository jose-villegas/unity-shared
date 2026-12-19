using System;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

[assembly: InternalsVisibleTo("Shared.Baiyuandian.Tests")]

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

        protected override void Awake()
        {
            base.Awake();
            if (isActiveAndEnabled)
            {
                picture = GetComponentInChildren<RawImage>().rectTransform;
                OnRectTransformDimensionsChange();
            }
        }

        private void OnRectTransformDimensionsChange()
        {
            if (picture != null)
            {
                Fit(picture, ((RectTransform)transform).rect.size);
            }
        }

        internal static void Fit(RectTransform screen, Vector2 size)
        {
            // Keep the backdrop and its input area full-screen on rotation.
            screen.localScale = Vector3.one * (size.x > size.y ? LandscapeScale : 1f);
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

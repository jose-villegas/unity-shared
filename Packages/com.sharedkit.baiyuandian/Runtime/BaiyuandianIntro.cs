using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Shared.Baiyuandian
{
    public class BaiyuandianIntro : IntroVideo.IntroVideo
    {
        public const string FileName = "Baiyuandian.mp4";
        internal const int BaseRate = 60;
        internal static IReadOnlyList<int> FrameRates { get; } = Array.AsReadOnly(new[] { 120, 90, BaseRate });
        private const float LandscapeScale = 0.5f;
        private RectTransform picture;
        private int refreshRate;
        private int videoRate = BaseRate;
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidIntroSurfaceRate surfaceRate;
#endif

#if UNITY_EDITOR
        public static Func<string> EditorPreview { get; set; }
#endif

        protected override int PlaybackRefreshRate => refreshRate;

#if UNITY_ANDROID && !UNITY_EDITOR
        protected override void OnPlaybackStarting()
        {
            if (videoRate > BaseRate)
            {
                surfaceRate = AndroidIntroSurfaceRate.Request(videoRate);
            }
        }

        protected override void ReleasePlayback()
        {
            if (surfaceRate != null)
            {
                surfaceRate.Dispose();
            }
            else if (videoRate > BaseRate && Debug.isDebugBuild)
            {
                Debug.Log("Baiyuandian intro: Android surface vote never applied.");
            }
        }

        protected override bool PlaybackReleased => surfaceRate == null || surfaceRate.Released;

        protected override void CancelPendingRelease()
        {
            surfaceRate?.CancelPendingClear();
        }

        protected override void OnReleaseTimedOut()
        {
            surfaceRate?.ReportTimeout();
        }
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
            var display = (int)Math.Round(Screen.currentResolution.refreshRateRatio.value);
#if UNITY_EDITOR
            var path = EditorPreview?.Invoke();
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            refreshRate = display;
#else
#if UNITY_ANDROID
            var rates = AndroidIntroRates.Choose(display);
#else
            var rates = ChooseRates(display, Array.Empty<int>(), _ => true);
#endif
            refreshRate = rates.Display;
            videoRate = rates.Video;
            var path = Application.streamingAssetsPath + "/" + VideoFileName(videoRate);
#endif
            SetUrl(source, path);
            return true;
        }

        protected override bool TrySetFallbackSource(VideoPlayer source)
        {
            if (videoRate == BaseRate)
            {
                return false;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            ReleasePlayback();
#endif
            videoRate = BaseRate;
            SetUrl(source, Application.streamingAssetsPath + "/" + FileName);
            return true;
        }

        private static void SetUrl(VideoPlayer source, string path)
        {
            source.source = VideoSource.Url;
            source.url = Path.IsPathRooted(path) ? new Uri(path).AbsoluteUri : path;
        }

        internal static string VideoFileName(int rate)
        {
            return rate == BaseRate ? FileName : $"Baiyuandian-{rate}.mp4";
        }

        internal static (int Video, int Display) ChooseRates(
            int current, IReadOnlyList<int> alternatives, Func<int, bool> canDecode)
        {
            var maximum = current;
            foreach (var rate in alternatives)
            {
                maximum = Math.Max(maximum, rate);
            }

            foreach (var video in FrameRates)
            {
                if (video <= maximum && (video == BaseRate || canDecode(video)))
                {
                    return (video, BestDisplayRate(video, current, maximum, alternatives));
                }
            }

            return (BaseRate, maximum);
        }

        private static int BestDisplayRate(int video, int current, int maximum, IReadOnlyList<int> alternatives)
        {
            // Use an even cadence when a matching mode exists; otherwise keep the fastest display mode.
            var display = current % video == 0 ? current : 0;
            foreach (var rate in alternatives)
            {
                if (rate % video == 0)
                {
                    display = Math.Max(display, rate);
                }
            }

            return display > 0 ? display : maximum;
        }
    }
}

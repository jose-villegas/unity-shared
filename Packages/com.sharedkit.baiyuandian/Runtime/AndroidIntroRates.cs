#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Android;

namespace Shared.Baiyuandian
{
    internal static class AndroidIntroRates
    {
        private const string Avc = "video/avc";
        private const int Width = 1920;
        private const int Height = 1080;

        internal static (int Video, int Display) Choose(int current)
        {
            var modes = new List<int>();
            var active = current;
            var selected = (Video: BaiyuandianIntro.BaseRate, Display: current);
            try
            {
                selected = Probe(modes, ref active);
            }
            catch (Exception)
            {
                // A failed platform probe must never prevent the baseline video from opening.
            }
            if (Debug.isDebugBuild)
            {
                Debug.Log($"Baiyuandian intro: display [{string.Join(", ", modes)}] Hz (active {active}), "
                    + $"clip {selected.Video} fps, Unity target {selected.Display} fps (was {Application.targetFrameRate}).");
            }
            return selected;
        }

        private static (int Video, int Display) Probe(List<int> modes, ref int active)
        {
            var activity = AndroidApplication.currentActivity;
            if (activity == null)
            {
                return (BaiyuandianIntro.BaseRate, active);
            }

            ReadModes(activity, modes, out active);
            var preferred = BaiyuandianIntro.ChooseRates(active, modes, _ => true);
            if (preferred.Video == BaiyuandianIntro.BaseRate)
            {
                return preferred;
            }

            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            if (version.GetStatic<int>("SDK_INT") >= 29)
            {
                using var capabilities = PreferredAvcCapabilities();
                if (capabilities != null)
                {
                    return BaiyuandianIntro.ChooseRates(active, modes, rate => Supports(capabilities, rate));
                }
            }
            return BaiyuandianIntro.ChooseRates(active, modes, _ => false);
        }

        private static void ReadModes(AndroidJavaObject activity, List<int> rates, out int current)
        {
            using var manager = activity.Call<AndroidJavaObject>("getWindowManager");
            using var display = manager.Call<AndroidJavaObject>("getDefaultDisplay");
            using var active = display.Call<AndroidJavaObject>("getMode");
            var width = active.Call<int>("getPhysicalWidth");
            var height = active.Call<int>("getPhysicalHeight");
            current = (int)Math.Round(active.Call<float>("getRefreshRate"));
            var modes = display.Call<AndroidJavaObject[]>("getSupportedModes");
            try
            {
                foreach (var mode in modes)
                {
                    // A short intro shouldn't change the screen resolution.
                    if (mode.Call<int>("getPhysicalWidth") == width && mode.Call<int>("getPhysicalHeight") == height)
                    {
                        rates.Add((int)Math.Round(mode.Call<float>("getRefreshRate")));
                    }
                }
            }
            finally
            {
                DisposeEntries(modes);
            }
        }

        private static AndroidJavaObject PreferredAvcCapabilities()
        {
            using var list = new AndroidJavaObject("android.media.MediaCodecList", 0); // REGULAR_CODECS
            var codecs = list.Call<AndroidJavaObject[]>("getCodecInfos");
            try
            {
                foreach (var codec in codecs)
                {
                    // Unity owns codec selection; check the first hardware AVC decoder in platform preference order.
                    if (!codec.Call<bool>("isEncoder") && codec.Call<bool>("isHardwareAccelerated")
                        && Array.Exists(codec.Call<string[]>("getSupportedTypes"), type => type == Avc))
                    {
                        using var avc = codec.Call<AndroidJavaObject>("getCapabilitiesForType", Avc);
                        return avc.Call<AndroidJavaObject>("getVideoCapabilities");
                    }
                }
                return null;
            }
            finally
            {
                DisposeEntries(codecs);
            }
        }

        private static void DisposeEntries(AndroidJavaObject[] entries)
        {
            if (entries == null)
            {
                return;
            }
            foreach (var entry in entries)
            {
                entry?.Dispose();
            }
        }

        private static bool Supports(AndroidJavaObject capabilities, int rate)
        {
            if (!capabilities.Call<bool>("areSizeAndRateSupported", Width, Height, (double)rate))
            {
                return false;
            }

            using var points = capabilities.Call<AndroidJavaObject>("getSupportedPerformancePoints");
            if (points == null)
            {
                // Size/rate limits alone describe the bitstream, not real-time throughput.
                using var achievable = capabilities.Call<AndroidJavaObject>("getAchievableFrameRatesFor", Width, Height);
                using var lower = achievable?.Call<AndroidJavaObject>("getLower");
                return lower != null && lower.Call<double>("doubleValue") >= rate;
            }

            using var required = new AndroidJavaObject(
                "android.media.MediaCodecInfo$VideoCapabilities$PerformancePoint", Width, Height, rate);
            var count = points.Call<int>("size");
            for (var index = 0; index < count; index++)
            {
                using var point = points.Call<AndroidJavaObject>("get", index);
                if (point.Call<bool>("covers", required))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
#endif

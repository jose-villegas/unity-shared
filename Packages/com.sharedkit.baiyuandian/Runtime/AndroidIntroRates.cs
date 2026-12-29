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
            var activity = AndroidApplication.currentActivity;
            if (activity == null)
            {
                return (BaiyuandianIntro.BaseRate, current);
            }

            var modes = new List<int>();
            try
            {
                ReadModes(activity, modes, out current);
                var preferred = BaiyuandianIntro.ChooseRates(current, modes, _ => true);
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
                        return BaiyuandianIntro.ChooseRates(current, modes, rate => Supports(capabilities, rate));
                    }
                }
            }
            catch (AndroidJavaException)
            {
                // Incomplete vendor capabilities shouldn't stop the baseline video.
            }

            return BaiyuandianIntro.ChooseRates(current, modes, _ => false);
        }

        private static void ReadModes(AndroidJavaObject activity, List<int> rates, out int current)
        {
            using var manager = activity.Call<AndroidJavaObject>("getWindowManager");
            using var display = manager.Call<AndroidJavaObject>("getDefaultDisplay");
            using var active = display.Call<AndroidJavaObject>("getMode");
            var width = active.Call<int>("getPhysicalWidth");
            var height = active.Call<int>("getPhysicalHeight");
            current = (int)Math.Round(active.Call<float>("getRefreshRate"));
            foreach (var mode in display.Call<AndroidJavaObject[]>("getSupportedModes"))
            {
                using (mode)
                {
                    // A short intro shouldn't change the screen resolution.
                    if (mode.Call<int>("getPhysicalWidth") == width && mode.Call<int>("getPhysicalHeight") == height)
                    {
                        rates.Add((int)Math.Round(mode.Call<float>("getRefreshRate")));
                    }
                }
            }
        }

        private static AndroidJavaObject PreferredAvcCapabilities()
        {
            using var list = new AndroidJavaObject("android.media.MediaCodecList", 0); // REGULAR_CODECS
            AndroidJavaObject capabilities = null;
            foreach (var codec in list.Call<AndroidJavaObject[]>("getCodecInfos"))
            {
                using (codec)
                {
                    // Unity owns codec selection; check the first hardware AVC decoder in platform preference order.
                    if (capabilities == null && !codec.Call<bool>("isEncoder") && codec.Call<bool>("isHardwareAccelerated")
                        && Array.Exists(codec.Call<string[]>("getSupportedTypes"), type => type == Avc))
                    {
                        using var avc = codec.Call<AndroidJavaObject>("getCapabilitiesForType", Avc);
                        capabilities = avc.Call<AndroidJavaObject>("getVideoCapabilities");
                    }
                }
            }
            return capabilities;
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

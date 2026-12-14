using System.Globalization;
#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
#endif

namespace Shared.Leaderboards
{
    /// <summary>
    /// The player's country, as the device says: its SIM's, else its mobile network's, else the region of its
    /// locale, as an upper-case ISO 3166 code (<c>BR</c>). Empty when none of them says (a tablet on Wi-Fi whose
    /// locale has no region). Off Android only the locale's region is read.
    /// </summary>
    public static class DeviceCountry
    {
        public static string Code()
        {
            string sim = null;
            string network = null;
            var locale = CultureInfo.CurrentCulture.Name;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var telephony = activity.Call<AndroidJavaObject>("getSystemService", "phone");
                if (telephony != null)
                {
                    sim = telephony.Call<string>("getSimCountryIso");
                    network = telephony.Call<string>("getNetworkCountryIso");
                }

                // The player's culture is invariant on Android; the phone's own locale says the region.
                using var localeClass = new AndroidJavaClass("java.util.Locale");
                using var defaultLocale = localeClass.CallStatic<AndroidJavaObject>("getDefault");
                locale = defaultLocale.Call<string>("toLanguageTag");
            }
            catch (Exception exception)
            {
                LeaderboardLog.LogWarn($"Couldn't read the phone's country ({exception.Message}); using the locale's");
            }
#endif
            return CountryOf(sim, network, locale);
        }

        /// <summary>The first of the SIM's country, the network's and the locale tag's region that is a country code.</summary>
        public static string CountryOf(string sim, string network, string localeTag)
        {
            return Letters(sim) ?? Letters(network) ?? RegionOf(localeTag) ?? string.Empty;
        }

        // A language tag's region: a two-letter part after the language (pt-BR, zh-Hant-TW, en_GB).
        private static string RegionOf(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return null;
            }

            var parts = tag.Split('-', '_');
            for (var i = 1; i < parts.Length; i++)
            {
                var region = Letters(parts[i]);
                if (region != null)
                {
                    return region;
                }
            }

            return null;
        }

        private static string Letters(string code)
        {
            if (code == null || code.Length != 2 || !IsLetter(code[0]) || !IsLetter(code[1]))
            {
                return null;
            }

            return code.ToUpperInvariant();
        }

        private static bool IsLetter(char character)
        {
            return character is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
        }
    }
}

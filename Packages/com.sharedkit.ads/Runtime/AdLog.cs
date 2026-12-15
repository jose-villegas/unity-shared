using System;
using UnityEngine;

namespace Shared.Ads
{
    /// <summary>
    /// Where the package's log lines go. The game may point them at its own logger (one that drops
    /// <see cref="Info"/> from release builds, say); by default they go to the Unity console. Null drops them.
    /// </summary>
    public static class AdLog
    {
        /// <summary>What happened, for following a run: each ad and how it ended.</summary>
        public static Action<string> Info = message => Debug.Log("[Ads] " + message);

        /// <summary>Something failed and was handled: an ad that didn't load or didn't show.</summary>
        public static Action<string> Warn = message => Debug.LogWarning("[Ads] " + message);

        internal static void LogInfo(string message)
        {
            Info?.Invoke(message);
        }

        internal static void LogWarn(string message)
        {
            Warn?.Invoke(message);
        }
    }
}

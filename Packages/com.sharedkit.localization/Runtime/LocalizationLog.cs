using System;
using UnityEngine;

namespace Shared.Localization
{
    /// <summary>
    /// Where the package's log lines go. The game may point them at its own logger (one that drops
    /// <see cref="Info"/> from release builds, say); by default they go to the Unity console. Null drops them.
    /// </summary>
    public static class LocalizationLog
    {
        /// <summary>What happened, for following a launch: the device's locale and the language it gave.</summary>
        public static Action<string> Info = message => Debug.Log("[Localization] " + message);

        /// <summary>Something is missing and was covered: a key written from the source table.</summary>
        public static Action<string> Warn = message => Debug.LogWarning("[Localization] " + message);

        /// <summary>Something is wrong in the data: a key in no table, a table with no header.</summary>
        public static Action<string> Error = message => Debug.LogError("[Localization] " + message);

        internal static void LogInfo(string message)
        {
            Info?.Invoke(message);
        }

        internal static void LogWarn(string message)
        {
            Warn?.Invoke(message);
        }

        internal static void LogError(string message)
        {
            Error?.Invoke(message);
        }
    }
}

using System;
using UnityEngine;

namespace Shared.Haptics
{
    /// <summary>
    /// Where the package's log lines go. The game may point them at its own logger; by default they go to the Unity
    /// console. Null drops them.
    /// </summary>
    public static class HapticsLog
    {
        /// <summary>The device's vibrator couldn't be reached or refused a pulse; haptics are off from then.</summary>
        public static Action<string> Warn = message => Debug.LogWarning("[Haptics] " + message);

        internal static void LogWarn(string message)
        {
            Warn?.Invoke(message);
        }
    }
}

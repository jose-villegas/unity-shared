using System;
using UnityEngine;

namespace Shared.Sound
{
    /// <summary>
    /// Where the package's log lines go. The game may point them at its own logger; by default they go to the Unity
    /// console. Null drops them.
    /// </summary>
    public static class SoundLog
    {
        /// <summary>A clip couldn't be loaded, or a sound names a group the player doesn't have. Once for each.</summary>
        public static Action<string> Warn = message => Debug.LogWarning("[Sound] " + message);

        internal static void LogWarn(string message)
        {
            Warn?.Invoke(message);
        }
    }
}

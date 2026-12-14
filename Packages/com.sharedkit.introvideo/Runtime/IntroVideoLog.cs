using System;
using UnityEngine;

namespace Shared.IntroVideo
{
    /// <summary>
    /// Where the package's log lines go. The game may point them at its own logger; by default they go to the Unity
    /// console. Null drops them.
    /// </summary>
    public static class IntroVideoLog
    {
        /// <summary>Something failed and was handled: a video that couldn't play, or didn't end in time.</summary>
        public static Action<string> Warn = message => Debug.LogWarning("[IntroVideo] " + message);

        internal static void LogWarn(string message)
        {
            Warn?.Invoke(message);
        }
    }
}

using System;
using UnityEngine;

namespace Shared.Leaderboards
{
    /// <summary>
    /// Where the package's log lines go. The game may point them at its own logger (one that drops
    /// <see cref="Info"/> from release builds, say); by default they go to the Unity console. Null drops them.
    /// </summary>
    public static class LeaderboardLog
    {
        /// <summary>What happened, for following a run: sign-ins, scores that went nowhere.</summary>
        public static Action<string> Info = message => Debug.Log("[Leaderboard] " + message);

        /// <summary>Something failed and was handled: a score kept for later, a page that didn't load.</summary>
        public static Action<string> Warn = message => Debug.LogWarning("[Leaderboard] " + message);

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

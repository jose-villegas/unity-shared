using System;
using System.IO;
using UnityEngine;

namespace Shared.Persistence
{
    /// <summary>
    /// The saves of whoever sits at this machine: PlayerPrefs and the game's data folder, which every editor of a
    /// project shares. While Unity runs tests they are refused, so a test that reaches them fails instead of changing
    /// them. The package's own backends ask here; a game's own code that touches them can too.
    /// </summary>
    public static class RealStore
    {
        // Null unless refused. Set by the editor's test guard, on the main thread: only there Unity tells its path.
        private static volatile string refusedFolder;

        /// <summary>Whether tests are running, and so the real saves are out of reach.</summary>
        public static bool IsRefused => refusedFolder != null;

        /// <summary>
        /// Throws while tests run, and logs an error, which fails the test even if something catches the exception.
        /// </summary>
        /// <param name="what">What was about to be touched.</param>
        public static void Check(string what)
        {
            if (!IsRefused)
            {
                return;
            }

            var problem = $"A test reached the real {what}. Give it a MemoryBackend, or a folder of its own.";
            Debug.LogError(problem);
            throw new InvalidOperationException(problem);
        }

        /// <summary>The same for a folder, if it is the game's data folder or one in it.</summary>
        public static void CheckFolder(string folder)
        {
            var refused = refusedFolder;
            if (refused != null && WithEnd(folder).StartsWith(WithEnd(refused), StringComparison.OrdinalIgnoreCase))
            {
                Check("saves in " + folder);
            }
        }

        internal static void Refuse(string dataFolder)
        {
            refusedFolder = dataFolder ?? throw new ArgumentNullException(nameof(dataFolder));
        }

        internal static void Allow()
        {
            refusedFolder = null;
        }

        private static string WithEnd(string folder)
        {
            return Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
        }
    }
}

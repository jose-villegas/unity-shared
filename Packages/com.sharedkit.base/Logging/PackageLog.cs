using System;
using UnityEngine;

namespace Shared.Logging
{
    /// <summary>
    /// What one package logs. A package makes one under its own name and keeps it; the project decides through
    /// <see cref="Write"/> where the lines of all packages go.
    /// </summary>
    public sealed class PackageLog
    {
        private readonly string _package;

        /// <param name="package">The name that stands before each line, such as "Sound". It can't be empty.</param>
        public PackageLog(string package)
        {
            if (string.IsNullOrEmpty(package))
            {
                throw new ArgumentException("A log needs the name of its package.", nameof(package));
            }

            _package = package;
        }

        /// <summary>
        /// Where the lines of all packages go: the package's name, the type and the message. By default they go to the
        /// Unity console as "[package] message". Null drops them. To put the default back later, keep the earlier value
        /// before setting another.
        /// <para>It may be set at any time and counts from the next line on. It is called on the thread that logs, which
        /// need not be the main one, and what it throws reaches the code that logs. It stays set between Play Modes when
        /// the Editor doesn't reload the domain.</para>
        /// </summary>
        public static Action<string, LogType, string> Write { get; set; } = WriteToConsole;

        /// <summary>What happened, for following a run.</summary>
        [HideInCallstack]
        public void Info(string message)
        {
            Write?.Invoke(_package, LogType.Log, message);
        }

        /// <summary>Something failed or is missing, and was handled.</summary>
        [HideInCallstack]
        public void Warn(string message)
        {
            Write?.Invoke(_package, LogType.Warning, message);
        }

        /// <summary>Something is wrong and needs to be put right.</summary>
        [HideInCallstack]
        public void Error(string message)
        {
            Write?.Invoke(_package, LogType.Error, message);
        }

        [HideInCallstack]
        private static void WriteToConsole(string package, LogType type, string message)
        {
            Debug.unityLogger.Log(type, "[" + package + "] " + message);
        }
    }
}

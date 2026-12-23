using System;
using System.Collections.Generic;

namespace Shared.Persistence
{
    /// <summary>
    /// What a document is: its name, its class, its version and how to come from the versions before. Kept in a static
    /// field of the game.
    /// </summary>
    public sealed class SaveType<T> where T : class
    {
        private const int LongestName = 64;
        // What was set aside has a name made from the first, and may be set aside itself.
        private const int LongestOtherName = 128;

        private readonly Dictionary<int, Step> steps = new();
        private Func<T, string> check;

        public string Name { get; }

        public int Version { get; }

        /// <param name="name">
        /// Up to 64 lower-case letters, digits, '.', '-' and '_', a letter or digit first and last.
        /// </param>
        /// <param name="version">
        /// From 1. Goes up when a field changed its meaning, and whenever losing a new one would matter: an older game,
        /// after a downgrade or on another device, reads a save of the same version, leaves out the fields it doesn't
        /// know and stores the rest. For reading old saves a new field needs no new version: it keeps its
        /// initializer's value.
        /// </param>
        public SaveType(string name, int version) : this(name, version, LongestName)
        {
        }

        private SaveType(string name, int version, int longestName)
        {
            if (!IsName(name, longestName))
            {
                throw new ArgumentException($"\"{name}\" is no name for a save.", nameof(name));
            }

            if (version < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(version), version, "Versions start at 1.");
            }

            Name = name;
            Version = version;
        }

        /// <summary>
        /// How a save of version <paramref name="from"/>, read as <typeparamref name="TOld"/>, becomes one of the next.
        /// </summary>
        public SaveType<T> Upgrade<TOld, TNew>(int from, Func<TOld, TNew> step) where TOld : class where TNew : class
        {
            if (step == null)
            {
                throw new ArgumentNullException(nameof(step));
            }

            if (from < 1 || from >= Version)
            {
                throw new ArgumentOutOfRangeException(nameof(from), from, $"Steps lead up to version {Version}.");
            }

            var follows = from + 1 == Version ? typeof(T) : steps.TryGetValue(from + 1, out var next) ? next.Old : null;
            var before = steps.TryGetValue(from - 1, out var previous) ? previous.New : null;
            if ((follows != null && follows != typeof(TNew)) || (before != null && before != typeof(TOld)))
            {
                throw new ArgumentException($"The step from version {from} doesn't fit the one next to it.", nameof(step));
            }

            steps.Add(from, new Step(typeof(TOld), typeof(TNew), (format, bytes) => format.Read<TOld>(bytes),
                old => step((TOld)old)));
            return this;
        }

        /// <summary>
        /// Looks at a document after reading and before writing: null, or why the game can't use it. Such a save counts
        /// as unreadable, and such a document isn't written. May run on a worker thread, so it looks at the document
        /// alone and at nothing of Unity's.
        /// </summary>
        public SaveType<T> Check(Func<T, string> problem)
        {
            check = problem;
            return this;
        }

        /// <summary>
        /// Throws if a save of version <paramref name="oldest"/> or a later one couldn't be brought up to this one. For a
        /// game's tests: on a player's device a forgotten step makes the save unreadable.
        /// </summary>
        public void RequireStepsFrom(int oldest)
        {
            if (oldest < 1 || oldest > Version)
            {
                throw new ArgumentOutOfRangeException(nameof(oldest), oldest, $"Versions go from 1 to {Version}.");
            }

            for (var from = oldest; from < Version; from++)
            {
                if (!steps.ContainsKey(from))
                {
                    throw new InvalidOperationException($"\"{Name}\" has no step from version {from}.");
                }
            }
        }

        /// <summary>The same type under another name, as for a save that was set aside.</summary>
        public SaveType<T> Named(string name)
        {
            var other = new SaveType<T>(name, Version, LongestOtherName) { check = check };
            foreach (var step in steps)
            {
                other.steps.Add(step.Key, step.Value);
            }

            return other;
        }

        internal string FindProblem(T value)
        {
            return check?.Invoke(value);
        }

        /// <summary>Reads a document of this version or an older one. Throws if it can't.</summary>
        internal T Read(ISaveFormat format, byte[] bytes, int version)
        {
            object value;
            if (version == Version)
            {
                value = format.Read<T>(bytes);
            }
            else if (steps.TryGetValue(version, out var first))
            {
                value = first.Read(format, bytes);
            }
            else
            {
                throw new FormatException($"There is no step from version {version}.");
            }

            for (var from = version; from < Version && value != null; from++)
            {
                if (!steps.TryGetValue(from, out var step))
                {
                    throw new FormatException($"There is no step from version {from}.");
                }

                value = step.Apply(value);
            }

            var problem = value == null ? "It is empty." : FindProblem((T)value);
            return problem == null ? (T)value : throw new FormatException(problem);
        }

        private static bool IsName(string name, int longest)
        {
            if (string.IsNullOrEmpty(name) || name.Length > longest)
            {
                return false;
            }

            foreach (var letter in name)
            {
                if (!IsLetterOrDigit(letter) && letter != '.' && letter != '-' && letter != '_')
                {
                    return false;
                }
            }

            return IsLetterOrDigit(name[0]) && IsLetterOrDigit(name[name.Length - 1]);
        }

        // Lower case only: some file systems take two names that differ in case for one.
        private static bool IsLetterOrDigit(char letter)
        {
            return (letter >= 'a' && letter <= 'z') || (letter >= '0' && letter <= '9');
        }

        private sealed class Step
        {
            internal readonly Type Old;
            internal readonly Type New;
            internal readonly Func<ISaveFormat, byte[], object> Read;
            internal readonly Func<object, object> Apply;

            internal Step(Type old, Type @new, Func<ISaveFormat, byte[], object> read, Func<object, object> apply)
            {
                Old = old;
                New = @new;
                Read = read;
                Apply = apply;
            }
        }
    }
}

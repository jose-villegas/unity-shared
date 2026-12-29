using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Shared.Persistence
{
    /// <summary>
    /// Keeps small saves in <see cref="PlayerPrefs"/>, each as one text under the game's prefix and its name. Everything
    /// runs on the main thread and is done when the call returns. Unity doesn't say whether the device took it.
    /// </summary>
    public sealed class PlayerPrefsBackend : ISaveBackend, IReplacingBackend
    {
        /// <summary>What Unity advises for one value.</summary>
        public const int UsualLongestText = 2048;

        // No save can have this name.
        private const string NamesKey = "#names";
        private const string Store = "PlayerPrefs";

        private readonly string prefix;
        private readonly int longestText;

        public BackendTraits Traits => BackendTraits.Inline;

        /// <param name="prefix">Before every key, so that no other value of the game is touched.</param>
        /// <param name="longestText">
        /// A save whose text is longer is answered with <see cref="SaveStatus.Failed"/>. The text is a third longer than
        /// the save and has a line of its own: 2048 characters hold about 1400 bytes. One that is set aside may be longer,
        /// or it would be in the way for good.
        /// </param>
        public PlayerPrefsBackend(string prefix, int longestText = UsualLongestText)
        {
            if (string.IsNullOrEmpty(prefix))
            {
                throw new ArgumentException("The keys need a prefix.", nameof(prefix));
            }

            if (longestText < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(longestText), longestText, "Nothing would fit.");
            }

            RealStore.Check(Store);
            this.prefix = prefix;
            this.longestText = longestText;
        }

        /// <summary>There is no older state: a value is replaced at once.</summary>
        public Task<BackendAnswer> ReadAsync(string name, bool older)
        {
            var stored = older ? null : Look(name);
            return Answer(stored == null
                ? new BackendAnswer(SaveStatus.Missing)
                : new BackendAnswer(StatusOf(stored), stored.Content, stored.Revision, ProblemOf(stored)));
        }

        public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
        {
            var stored = Look(name);
            if (stored != null && stored.State != FileCopyState.Whole)
            {
                return Answer(new BackendAnswer(StatusOf(stored), detail: ProblemOf(stored)));
            }

            return Put(name, bytes, stored, expected);
        }

        Task<BackendAnswer> IReplacingBackend.ReplaceAsync(string name, byte[] bytes, string expected, bool keepsOlder)
        {
            return Put(name, bytes, Look(name), expected);
        }

        private Task<BackendAnswer> Put(string name, byte[] bytes, FileCopy stored, string expected)
        {
            if (stored?.Revision != expected)
            {
                return Answer(new BackendAnswer(SaveStatus.Conflict));
            }

            // The number of a damaged one means nothing.
            var before = stored?.State == FileCopyState.Whole ? stored.Number : 0;
            var line = FileCopy.LineOf(before + 1, bytes, out var revision);
            var text = Convert.ToBase64String(line.Concat(bytes).ToArray());
            if (text.Length > longestText && !name.Contains(OpenDocument.Kept))
            {
                return Answer(new BackendAnswer(SaveStatus.Failed,
                    detail: $"The save takes {text.Length} characters, and up to {longestText} are allowed."));
            }

            return Answer(() =>
            {
                // Listed first: a name without a save is harmless, a save nobody finds isn't.
                var names = Names();
                if (names.Add(name))
                {
                    SetNames(names);
                }

                PlayerPrefs.SetString(prefix + name, text);
                PlayerPrefs.Save();
                return new BackendAnswer(SaveStatus.Done, revision: revision);
            });
        }

        public Task<BackendAnswer> DeleteAsync(string name, string expected)
        {
            var stored = Look(name);
            if (stored == null)
            {
                return Answer(new BackendAnswer(SaveStatus.Missing));
            }

            if (stored.Revision != expected)
            {
                return Answer(new BackendAnswer(SaveStatus.Conflict));
            }

            return Answer(() =>
            {
                PlayerPrefs.DeleteKey(prefix + name);
                var names = Names();
                names.Remove(name);
                SetNames(names);
                PlayerPrefs.Save();
                return new BackendAnswer(SaveStatus.Done);
            });
        }

        public Task<SaveList> ListAsync(string prefix)
        {
            var names = Names()
                .Where(name => name.StartsWith(prefix, StringComparison.Ordinal) && PlayerPrefs.HasKey(this.prefix + name))
                .ToArray();
            return Task.FromResult(new SaveList(SaveStatus.Done, names));
        }

        // PlayerPrefs can't say which keys there are.
        private SortedSet<string> Names()
        {
            RealStore.Check(Store);
            var names = PlayerPrefs.GetString(prefix + NamesKey, "")
                .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return new SortedSet<string>(names, StringComparer.Ordinal);
        }

        private void SetNames(SortedSet<string> names)
        {
            if (names.Count == 0)
            {
                PlayerPrefs.DeleteKey(prefix + NamesKey);
                return;
            }

            PlayerPrefs.SetString(prefix + NamesKey, string.Join("\n", names));
        }

        private FileCopy Look(string name)
        {
            RealStore.Check(Store);
            if (!PlayerPrefs.HasKey(prefix + name))
            {
                return null;
            }

            var text = PlayerPrefs.GetString(prefix + name, "");
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(text);
            }
            catch (FormatException)
            {
                bytes = Encoding.UTF8.GetBytes(text);
            }

            return FileCopy.Parse(null, bytes);
        }

        private static SaveStatus StatusOf(FileCopy stored)
        {
            return stored.State == FileCopyState.Whole ? SaveStatus.Done
                : stored.State == FileCopyState.Newer ? SaveStatus.NewerVersion : SaveStatus.Unreadable;
        }

        private static string ProblemOf(FileCopy stored)
        {
            return stored.State == FileCopyState.Whole ? null
                : stored.State == FileCopyState.Newer ? "Written by a later version of the package." : "The value is damaged.";
        }

        private static Task<BackendAnswer> Answer(BackendAnswer answer)
        {
            return Task.FromResult(answer);
        }

        private static Task<BackendAnswer> Answer(Func<BackendAnswer> change)
        {
            try
            {
                return Answer(change());
            }
            catch (PlayerPrefsException problem)
            {
                return Answer(new BackendAnswer(SaveStatus.Failed, detail: problem.Message));
            }
        }
    }
}

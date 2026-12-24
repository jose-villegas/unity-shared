using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>
    /// <see cref="ISettingsDocument"/> over whichever <see cref="ISaves"/> the game hands over. Loaded once, then read from
    /// memory; what only an earlier build has is asked for there each time. For the main thread.
    /// </summary>
    public sealed class Settings : ISettingsDocument
    {
        private const string Int = "int";
        private const string Float = "float";
        private const string String = "string";
        private const string Deleted = "deleted";

        private static readonly ConditionalWeakTable<ISaves, Dictionary<string, Settings>> Opens = new();

        private readonly ISaveDocument<SettingsSave> document;
        private ISettingsReader old;
        private Dictionary<string, SettingsEntry> values = new(StringComparer.Ordinal);

        // Whether the values here began with what was stored, and so may take its place.
        private bool seen;

        // Those whose answer the game may still go on from, in the order they were asked for. The document answers in that
        // order too, so once the game has gone on from one, all before it are old, also those that have yet to arrive.
        private readonly List<Task<SaveAnswer<SettingsSave>>> open = new();
        private SaveAnswer<SettingsSave> settled;

        // Those answered when the game last decided to keep the values here, for as long as they are the same.
        private readonly HashSet<SaveAnswer<SettingsSave>> kept = new();

        // Saves asked for during a load or while setting aside wait for it here, all for one answer.
        private int holds;
        private Pending<SaveAnswer<SettingsSave>> heldBack;

        public SaveAnswer<SettingsSave> Opened { get; private set; }

        private Settings(ISaveDocument<SettingsSave> document)
        {
            this.document = document;
        }

        /// <summary>
        /// Loads the settings. Over a backend that is <see cref="BackendTraits.Inline"/> the task is complete when this
        /// returns, so a game has them in its first frame. Opened again over the same <see cref="ISaves"/> they are the
        /// same object, loaded again, and what was set and not saved is gone: two would replace each other's values.
        /// </summary>
        /// <param name="name">The document's name, as in <see cref="SaveType{T}"/>.</param>
        /// <param name="old">
        /// Asked for what the document doesn't have, such as <see cref="PlayerPrefsKeys"/> for the settings of an earlier
        /// build. Never written to, so that build still finds its own.
        /// </param>
        public static async Task<Settings> OpenAsync(ISaves saves, string name, ISettingsReader old = null,
            CancellationToken ct = default)
        {
            if (saves == null)
            {
                throw new ArgumentNullException(nameof(saves));
            }

            var document = saves.Open(new SaveType<SettingsSave>(name, 1).Check(FindProblem));
            var opened = Opens.GetOrCreateValue(saves);
            if (!opened.TryGetValue(name, out var settings))
            {
                settings = new Settings(document);
                opened.Add(name, settings);
            }

            settings.old = old ?? settings.old;
            await settings.LoadAsync(ct);
            return settings;
        }

        public async Task<SaveAnswer<SettingsSave>> LoadAsync(CancellationToken ct = default)
        {
            holds++;
            try
            {
                var answer = await document.LoadAsync(ct);
                if (IsKnown(answer) || Opened == null || !IsKnown(Opened))
                {
                    Opened = answer;
                }

                if (IsKnown(answer))
                {
                    CloseUpTo(null);
                    Use(answer);
                }
                else
                {
                    open.Add(Task.FromResult(answer));
                }

                return answer;
            }
            finally
            {
                LetGo();
            }
        }

        public Task<SaveAnswer<SettingsSave>> SaveAsync(CancellationToken ct = default)
        {
            // One that is cancelled already isn't asked for at all.
            if (holds == 0 || ct.IsCancellationRequested)
            {
                return SaveNowAsync(ct);
            }

            heldBack ??= new Pending<SaveAnswer<SettingsSave>>();
            return heldBack.Wait(ct);
        }

        private void LetGo()
        {
            holds--;
            if (holds == 0 && heldBack != null)
            {
                _ = SaveHeldBackAsync();
            }
        }

        // The values here are still those that were to be saved.
        private async Task SaveHeldBackAsync()
        {
            var held = heldBack;
            heldBack = null;
            held.Finish(await SaveNowAsync(default));
        }

        private Task<SaveAnswer<SettingsSave>> SaveNowAsync(CancellationToken ct)
        {
            var entries = values.Values.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(Copy).ToList();
            LookThroughAnswers();
            var saving = document.SaveAsync(new SettingsSave { Entries = entries }, ct);
            open.Add(saving);
            return saving;
        }

        public bool Take(SaveAnswer<SettingsSave> answer)
        {
            if (!HasState(answer ?? throw new ArgumentNullException(nameof(answer))))
            {
                AskAgain(answer);
                return false;
            }

            if (!IsOpen(answer))
            {
                return true;
            }

            CloseUpTo(answer);
            Use(answer);
            if (answer.Status != SaveStatus.Unreadable)
            {
                document.Rebase(answer);
            }

            return true;
        }

        public bool Keep(SaveAnswer<SettingsSave> answer)
        {
            if (answer == null)
            {
                throw new ArgumentNullException(nameof(answer));
            }

            if (answer.Status == SaveStatus.Unreadable || answer.Status == SaveStatus.NewerVersion)
            {
                throw new ArgumentException("It has to be set aside.", nameof(answer));
            }

            if (!HasState(answer))
            {
                AskAgain(answer);
                return false;
            }

            // One that isn't open is old. If the values here were replaced since, there is nothing left of them to keep.
            if (!IsOpen(answer) || !seen)
            {
                return kept.Contains(answer);
            }

            document.Rebase(answer);
            kept.UnionWith(open.Where(asked => asked.IsCompleted).Select(asked => asked.Result));
            CloseUpTo(answer);
            return true;
        }

        public async Task<SaveAnswer<SettingsSave>> SetAsideAsync(CancellationToken ct = default)
        {
            holds++;
            try
            {
                return await document.SetAsideAsync(ct);
            }
            finally
            {
                LetGo();
            }
        }

        public bool Has(string key)
        {
            return TryFind(key, out var entry) ? entry.Kind != Deleted : old != null && old.Has(key);
        }

        public int GetInt(string key, int fallback)
        {
            if (!TryFind(key, out var entry))
            {
                return old == null ? fallback : old.GetInt(key, fallback);
            }

            return entry.Kind == Int && TryInt(entry.Text, out var value) ? value : fallback;
        }

        public float GetFloat(string key, float fallback)
        {
            if (!TryFind(key, out var entry))
            {
                return old == null ? fallback : old.GetFloat(key, fallback);
            }

            return entry.Kind == Float && TryFloat(entry.Text, out var value) ? value : fallback;
        }

        public string GetString(string key, string fallback)
        {
            if (!TryFind(key, out var entry))
            {
                return old == null ? fallback : old.GetString(key, fallback);
            }

            return entry.Kind == String ? entry.Text : fallback;
        }

        public void SetInt(string key, int value)
        {
            Set(key, Int, value.ToString(CultureInfo.InvariantCulture));
        }

        public void SetFloat(string key, float value)
        {
            Set(key, Float, value.ToString("G9", CultureInfo.InvariantCulture));
        }

        /// <summary>Null is kept as an empty text, as in PlayerPrefs.</summary>
        public void SetString(string key, string value)
        {
            Set(key, String, value ?? "");
        }

        public void Delete(string key)
        {
            Name(key);
            if (old != null && old.Has(key))
            {
                Set(key, Deleted, "");
            }
            else
            {
                values.Remove(key);
            }
        }

        private void Set(string key, string kind, string text)
        {
            values[Name(key)] = new SettingsEntry { Key = key, Kind = kind, Text = text };
        }

        private bool TryFind(string key, out SettingsEntry entry)
        {
            return values.TryGetValue(Name(key), out entry);
        }

        private void Use(SaveAnswer<SettingsSave> answer)
        {
            values = answer.TryGetCurrent(out var stored)
                ? stored.Value.Entries.Select(Copy).ToDictionary(entry => entry.Key, StringComparer.Ordinal)
                : new Dictionary<string, SettingsEntry>(StringComparer.Ordinal);
            seen = true;
            kept.Clear();
            if (heldBack != null)
            {
                // What it was to store is gone.
                heldBack.Finish(new SaveAnswer<SettingsSave>(SaveStatus.Conflict, stored, stored == null,
                    "Other values took the place of what was to be saved."));
                heldBack = null;
            }
        }

        private static bool IsKnown(SaveAnswer<SettingsSave> answer)
        {
            return answer.Status == SaveStatus.Done || answer.Status == SaveStatus.Missing;
        }

        /// <param name="answer">Null for one newer than all of them.</param>
        private void CloseUpTo(SaveAnswer<SettingsSave> answer)
        {
            open.RemoveRange(0, answer == null
                ? open.Count
                : open.FindLastIndex(asked => asked.IsCompletedSuccessfully && asked.Result == answer) + 1);
            settled = answer;
        }

        // The game gets to see a document's entries, in an answer, and could change them.
        private static SettingsEntry Copy(SettingsEntry entry)
        {
            return new SettingsEntry { Key = entry.Key, Kind = entry.Kind, Text = entry.Text };
        }

        private static bool HasState(SaveAnswer<SettingsSave> answer)
        {
            return answer.NothingStored || answer.TryGetCurrent(out _);
        }

        // Without this every later save would get the same answer, which doesn't help the game.
        private void AskAgain(SaveAnswer<SettingsSave> answer)
        {
            if (answer.Status == SaveStatus.Conflict || answer.Status == SaveStatus.Refused)
            {
                document.Rebase(answer);
            }
        }

        private bool IsOpen(SaveAnswer<SettingsSave> answer)
        {
            LookThroughAnswers();
            return open.Any(asked => asked.IsCompleted && asked.Result == answer);
        }

        // Looked at only when asked: a continuation of its own might not run any more when the app goes away.
        private void LookThroughAnswers()
        {
            var known = new HashSet<SaveAnswer<SettingsSave>>();
            open.RemoveAll(asked =>
            {
                if (!asked.IsCompleted)
                {
                    return false;
                }

                if (!asked.IsCompletedSuccessfully)
                {
                    return true;
                }

                var answer = asked.Result;
                seen |= answer.Status == SaveStatus.Done;
                return answer.Status == SaveStatus.Done || !HasState(answer) || answer == settled
                    || !known.Add(answer);
            });
        }

        private static string Name(string key)
        {
            return string.IsNullOrEmpty(key) ? throw new ArgumentException("A setting needs a key.", nameof(key)) : key;
        }

        private static string FindProblem(SettingsSave save)
        {
            if (save.Entries == null || save.Entries.Any(entry => entry == null || string.IsNullOrEmpty(entry.Key)))
            {
                return "A setting has no key.";
            }

            if (save.Entries.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count() != save.Entries.Count)
            {
                return "A setting is there twice.";
            }

            var broken = save.Entries.FirstOrDefault(entry => (entry.Kind == Int && !TryInt(entry.Text, out _))
                || (entry.Kind == Float && !TryFloat(entry.Text, out _)) || (entry.Kind == String && entry.Text == null));
            return broken == null ? null : $"\"{broken.Key}\" is no {broken.Kind}.";
        }

        private static bool TryInt(string text, out int value)
        {
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryFloat(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }
    }
}

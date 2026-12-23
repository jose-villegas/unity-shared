using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>
    /// <see cref="ISettings"/> as one document of whichever <see cref="ISaves"/> the game hands over. Loaded once, then
    /// read from memory. For the main thread.
    /// </summary>
    public sealed class Settings : ISettings
    {
        private const string Int = "int";
        private const string Float = "float";
        private const string String = "string";
        private const string Deleted = "deleted";

        private readonly ISaveDocument<SettingsSave> document;
        private readonly ISettingsReader old;
        private Dictionary<string, SettingsEntry> values = new(StringComparer.Ordinal);

        /// <summary>
        /// What opening them was answered with. Unless it is <see cref="SaveStatus.Done"/> or
        /// <see cref="SaveStatus.Missing"/>, the settings are not known: every one gives its older value or its fallback.
        /// Playing on like that is up to the game.
        /// </summary>
        public SaveAnswer<SettingsSave> Opened { get; private set; }

        private Settings(ISaveDocument<SettingsSave> document, ISettingsReader old)
        {
            this.document = document;
            this.old = old;
        }

        /// <summary>
        /// Loads the settings. Over a backend that is <see cref="BackendTraits.Inline"/> the task is complete when this
        /// returns, so a game has them in its first frame.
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

            var settings = new Settings(saves.Open(new SaveType<SettingsSave>(name, 1).Check(FindProblem)), old);
            settings.Opened = await settings.LoadAsync(ct);
            return settings;
        }

        /// <summary>
        /// Loads them again. What is stored takes the place of all values, those set since and not saved too. Any answer
        /// but <see cref="SaveStatus.Done"/> and <see cref="SaveStatus.Missing"/> changes nothing.
        /// </summary>
        public async Task<SaveAnswer<SettingsSave>> LoadAsync(CancellationToken ct = default)
        {
            var answer = await document.LoadAsync(ct);
            if (answer.Status == SaveStatus.Done || answer.Status == SaveStatus.Missing)
            {
                Use(answer);
            }

            return answer;
        }

        public Task<SaveAnswer<SettingsSave>> SaveAsync(CancellationToken ct = default)
        {
            var entries = values.Values.OrderBy(entry => entry.Key, StringComparer.Ordinal).ToList();
            return document.SaveAsync(new SettingsSave { Entries = entries }, ct);
        }

        /// <summary>
        /// Goes on with the state an answer brought: the one stored after <see cref="SaveStatus.Conflict"/> or
        /// <see cref="SaveStatus.Refused"/>, the one before after <see cref="SaveStatus.Unreadable"/>. False if it brought
        /// none.
        /// </summary>
        public bool Take(SaveAnswer<SettingsSave> answer)
        {
            if (answer == null)
            {
                throw new ArgumentNullException(nameof(answer));
            }

            if (!answer.NothingStored && !answer.TryGetCurrent(out _))
            {
                return false;
            }

            Use(answer);
            if (answer.Status != SaveStatus.Unreadable)
            {
                document.Rebase(answer);
            }

            return true;
        }

        /// <summary>
        /// Goes on with the values here: the next save may replace the state the answer brought. Throws for one that is
        /// unreadable or of a newer version, which has to be set aside.
        /// </summary>
        public void Keep(SaveAnswer<SettingsSave> answer)
        {
            document.Rebase(answer);
        }

        /// <summary>
        /// Moves an unreadable document away, as <see cref="ISaveDocument{T}.SetAsideAsync"/> does. The values here stay.
        /// </summary>
        public Task<SaveAnswer<SettingsSave>> SetAsideAsync(CancellationToken ct = default)
        {
            return document.SetAsideAsync(ct);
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

        // The entries are never changed, only replaced: one that is being saved may be read on another thread.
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
                ? stored.Value.Entries.ToDictionary(entry => entry.Key, StringComparer.Ordinal)
                : new Dictionary<string, SettingsEntry>(StringComparer.Ordinal);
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

using System;
using System.Collections.Generic;

namespace Shared.Localization
{
    /// <summary>
    /// The string tables and the language they are read in (<see cref="ILocalizer"/>). <see cref="LanguageSelection"/>
    /// sets the language. A lookup tries that language's table, then the tables it inherits from (Latin American
    /// Spanish from Spanish), then the source's; reaching the source for a language that doesn't inherit from it is
    /// logged once as a warning.
    /// </summary>
    public sealed class Localizer : ILocalizer, IDisposable
    {
        /// <summary>The name a counted key's template writes its count under (<c>{count}</c>).</summary>
        public const string CountName = "count";

        // A chain of inherited tables longer than this is a loop in the headers.
        private const int MaxInheritance = 8;

        private readonly LanguageSet languages;

        // Each missing key is reported once per language, so a line written every frame can't flood the log.
        private readonly HashSet<string> reported = new(StringComparer.Ordinal);

        private Language language;

        public Language Language => language;
        public IReadOnlyList<Language> Languages => languages.All;
        public Language Source => languages.Source;
        public LanguageSet Set => languages;

        public event Action<Language> LanguageChanged;

        public Localizer(LanguageSet languages)
        {
            this.languages = languages;
            language = languages.Source;
        }

        /// <summary>Lets go of the listeners, and of the <see cref="LocalizerHost"/> if this is its localizer.</summary>
        public void Dispose()
        {
            LocalizerHost.Detach(this);
            LanguageChanged = null;
        }

        public string Get(string key)
        {
            return TryFind(key, null, out var text) ? text : Missing(key);
        }

        public bool TryGet(string key, out string text)
        {
            return TryFind(key, null, out text);
        }

        public string Format(string key, string name, object value)
        {
            return NamedFormat.Apply(language.Culture, Get(key), name, value);
        }

        public string Format(string key, string firstName, object firstValue, string secondName, object secondValue)
        {
            return NamedFormat.Apply(language.Culture, Get(key), firstName, firstValue, secondName, secondValue);
        }

        public string Format(string key, string firstName, object firstValue, string secondName, object secondValue,
            string thirdName, object thirdValue)
        {
            return NamedFormat.Apply(language.Culture, Get(key), firstName, firstValue, secondName, secondValue,
                thirdName, thirdValue);
        }

        public string Plural(string key, long count)
        {
            var template = TryFind(key, count, out var text) ? text : Missing(key);
            return NamedFormat.Apply(language.Culture, template, CountName, count);
        }

        /// <summary>
        /// Writes in this language from now on (null for the source), telling <see cref="LanguageChanged"/> if it is
        /// a change. <see cref="LanguageSelection"/> calls it; a test may too.
        /// </summary>
        public void Use(Language next)
        {
            next ??= languages.Source;
            if (next == language)
            {
                return;
            }

            language = next;
            LanguageChanged?.Invoke(next);
        }

        private bool TryFind(string key, long? count, out string text)
        {
            var current = language;
            var reading = current;
            for (var depth = 0; reading != null && depth < MaxInheritance; depth++)
            {
                if (TryFindIn(reading, key, count, out text))
                {
                    return true;
                }

                if (reading == languages.Source)
                {
                    return false;
                }

                reading = languages.ParentOf(reading);
            }

            if (!TryFindIn(languages.Source, key, count, out text))
            {
                return false;
            }

            ReportOnce(current, key, false);
            return true;
        }

        // A counted lookup takes the count's plural form by the table's own rule, then the plain key, then the other
        // form: a table may give one text for every count.
        private static bool TryFindIn(Language reading, string key, long? count, out string text)
        {
            var table = reading.Table;
            if (count.HasValue &&
                table.TryGet(key + PluralRule.Suffix(reading.Plural.CategoryFor(count.Value)), out text))
            {
                return true;
            }

            return table.TryGet(key, out text) ||
                   (count.HasValue && table.TryGet(key + PluralRule.Suffix(PluralRule.Other), out text));
        }

        private string Missing(string key)
        {
            ReportOnce(language, key, true);
            return key;
        }

        private void ReportOnce(Language reading, string key, bool inNoTable)
        {
            if (!reported.Add(inNoTable ? key : reading.Code + ":" + key))
            {
                return;
            }

            if (inNoTable)
            {
                LocalizationLog.LogError($"'{key}' is in no string table; writing the key");
            }
            else
            {
                LocalizationLog.LogWarn($"'{key}' has no {reading.Code} text; writing the {languages.Source.Code}");
            }
        }
    }
}

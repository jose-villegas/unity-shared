using System;
using System.Collections.Generic;

namespace Shared.Localization
{
    /// <summary>
    /// The checks a game's tests run on its shipped tables, each problem a line saying which table and key: no key
    /// given twice and no line without one; a plural rule the package knows; an inherited table that exists and is not
    /// the table itself; every source key in every table or the table it inherits from, and no key only a translation
    /// has; a counted key with every form its language's rule reads and not also plain; and each translation filling
    /// the source's placeholder names. Adding a language is adding a table: these checks cover it with no change.
    /// </summary>
    public static class StringTableAudit
    {
        /// <summary>Every problem in the set's tables; empty when they are sound.</summary>
        public static IReadOnlyList<string> Problems(LanguageSet set)
        {
            var problems = new List<string>();
            foreach (var language in set.All)
            {
                CheckLines(language, problems);
                CheckInheritance(set, language, problems);
                CheckCountedKeys(language, problems);
            }

            var source = set.Source;
            var sourceKeys = BaseKeys(source.Table);
            for (var i = 1; i < set.All.Count; i++)
            {
                var language = set.All[i];
                CheckKeys(set, language, sourceKeys, problems);
                CheckPlaceholders(source, language, sourceKeys, problems);
            }

            return problems;
        }

        /// <summary>A table's keys without their plural suffixes: each counted key once.</summary>
        public static HashSet<string> BaseKeys(StringTable table)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in table.Keys)
            {
                keys.Add(PluralRule.BaseKey(key));
            }

            return keys;
        }

        /// <summary>The names a key's text fills, across all its plural forms.</summary>
        public static HashSet<string> Placeholders(StringTable table, string baseKey)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in table.Keys)
            {
                if (PluralRule.BaseKey(key) == baseKey && table.TryGet(key, out var text))
                {
                    names.UnionWith(NamedFormat.Names(text));
                }
            }

            return names;
        }

        private static string Names(HashSet<string> names)
        {
            var sorted = new List<string>(names);
            sorted.Sort(StringComparer.Ordinal);
            return "{" + string.Join(", ", sorted) + "}";
        }

        private static void CheckLines(Language language, List<string> problems)
        {
            foreach (var key in language.Table.Duplicates)
            {
                problems.Add($"{language}: '{key}' is given twice");
            }

            foreach (var line in language.Table.Malformed)
            {
                problems.Add($"{language}: line {line} has no key");
            }

            language.Table.Header.TryGetValue(LanguageSet.PluralField, out var plural);
            if (!PluralRule.TryGet(plural, out _))
            {
                problems.Add($"{language}: @plural '{plural}' is not a known rule");
            }
        }

        private static void CheckInheritance(LanguageSet set, Language language, List<string> problems)
        {
            if (language.InheritsCode == null)
            {
                return;
            }

            var parent = set.ParentOf(language);
            if (parent == null)
            {
                problems.Add($"{language}: inherits from {language.InheritsCode}, which no table is");
            }
            else if (parent == language)
            {
                problems.Add($"{language}: inherits from itself");
            }
        }

        private static void CheckCountedKeys(Language language, List<string> problems)
        {
            var table = language.Table;
            var counted = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in table.Keys)
            {
                if (PluralRule.IsForm(key))
                {
                    counted.Add(PluralRule.BaseKey(key));
                }
            }

            foreach (var baseKey in counted)
            {
                if (table.Contains(baseKey))
                {
                    problems.Add($"{language}: '{baseKey}' is given both plain and counted");
                }

                foreach (var category in language.Plural.Categories)
                {
                    if (!table.Contains(baseKey + PluralRule.Suffix(category)))
                    {
                        problems.Add($"{language}: '{baseKey}' has no {category} form, which its rule reads");
                    }
                }
            }
        }

        private static void CheckKeys(LanguageSet set, Language language, HashSet<string> sourceKeys,
            List<string> problems)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var reading = language;
            for (var depth = 0; reading != null && reading != set.Source && depth < 8; depth++)
            {
                keys.UnionWith(BaseKeys(reading.Table));
                reading = set.ParentOf(reading);
            }

            foreach (var key in sourceKeys)
            {
                if (!keys.Contains(key))
                {
                    problems.Add($"{language}: '{key}' is missing");
                }
            }

            foreach (var key in BaseKeys(language.Table))
            {
                if (!sourceKeys.Contains(key))
                {
                    problems.Add($"{language}: '{key}' is not in the source ({set.Source})");
                }
            }
        }

        private static void CheckPlaceholders(Language source, Language language, HashSet<string> sourceKeys,
            List<string> problems)
        {
            var keys = BaseKeys(language.Table);
            foreach (var key in sourceKeys)
            {
                if (!keys.Contains(key))
                {
                    continue;
                }

                var expected = Placeholders(source.Table, key);
                var actual = Placeholders(language.Table, key);
                if (!expected.SetEquals(actual))
                {
                    problems.Add($"{language}: '{key}' fills {Names(actual)} where the source fills {Names(expected)}");
                }
            }
        }
    }
}

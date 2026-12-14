using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Shared.Localization
{
    /// <summary>
    /// Fills a table's template by name: <c>{level}</c>, or <c>{points:N0}</c> with a .NET format after the colon,
    /// so a translation puts each value where its grammar wants it. <c>{{</c> and <c>}}</c> write a brace; a name with
    /// no value given stays as written, so a mistake shows on screen rather than throwing. Numbers and dates take the
    /// given culture's format (the language's, <see cref="Language.Culture"/>).
    /// </summary>
    public static class NamedFormat
    {
        [ThreadStatic] private static StringBuilder builder;

        public static string Apply(IFormatProvider culture, string template, string name, object value)
        {
            return Apply(culture, template, name, value, null, null, null, null);
        }

        public static string Apply(IFormatProvider culture, string template, string firstName, object firstValue,
            string secondName, object secondValue)
        {
            return Apply(culture, template, firstName, firstValue, secondName, secondValue, null, null);
        }

        public static string Apply(IFormatProvider culture, string template, string firstName, object firstValue,
            string secondName, object secondValue, string thirdName, object thirdValue)
        {
            if (string.IsNullOrEmpty(template) || (template.IndexOf('{') < 0 && template.IndexOf('}') < 0))
            {
                return template;
            }

            var text = builder ??= new StringBuilder(64);
            text.Clear();
            var i = 0;
            while (i < template.Length)
            {
                var c = template[i];
                if ((c == '{' || c == '}') && i + 1 < template.Length && template[i + 1] == c)
                {
                    text.Append(c);
                    i += 2;
                    continue;
                }

                var close = c == '{' ? template.IndexOf('}', i + 1) : -1;
                if (close < 0)
                {
                    text.Append(c);
                    i++;
                    continue;
                }

                var colon = template.IndexOf(':', i + 1, close - i - 1);
                var nameEnd = colon < 0 ? close : colon;
                var format = colon < 0 ? null : template.Substring(colon + 1, close - colon - 1);
                if (Matches(template, i + 1, nameEnd, firstName))
                {
                    Write(text, firstValue, format, culture);
                }
                else if (Matches(template, i + 1, nameEnd, secondName))
                {
                    Write(text, secondValue, format, culture);
                }
                else if (Matches(template, i + 1, nameEnd, thirdName))
                {
                    Write(text, thirdValue, format, culture);
                }
                else
                {
                    text.Append(template, i, close - i + 1);
                }

                i = close + 1;
            }

            return text.ToString();
        }

        /// <summary>The names a template's placeholders use, for checking a translation against its source.</summary>
        public static IReadOnlyCollection<string> Names(string template)
        {
            var names = new SortedSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(template))
            {
                return names;
            }

            for (var i = 0; i < template.Length; i++)
            {
                if (template[i] != '{')
                {
                    continue;
                }

                if (i + 1 < template.Length && template[i + 1] == '{')
                {
                    i++;
                    continue;
                }

                var close = template.IndexOf('}', i + 1);
                if (close < 0)
                {
                    break;
                }

                var colon = template.IndexOf(':', i + 1, close - i - 1);
                names.Add(template.Substring(i + 1, (colon < 0 ? close : colon) - i - 1).Trim());
                i = close;
            }

            return names;
        }

        private static bool Matches(string template, int start, int end, string name)
        {
            return name != null && end - start == name.Length &&
                   string.CompareOrdinal(template, start, name, 0, name.Length) == 0;
        }

        private static void Write(StringBuilder text, object value, string format, IFormatProvider culture)
        {
            if (value is IFormattable formattable)
            {
                text.Append(formattable.ToString(format, culture ?? CultureInfo.InvariantCulture));
            }
            else
            {
                text.Append(value);
            }
        }
    }
}

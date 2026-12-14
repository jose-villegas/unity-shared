using System.Collections.Generic;
using System.Globalization;

namespace Shared.Localization
{
    /// <summary>
    /// One language the game is written in, as its table's header declares it: its code (<c>pt-BR</c>), its name for
    /// itself, the device locales it is picked for, its plural rule, the script fonts it draws in, and the table it
    /// inherits from. A language is data: adding one is adding a table.
    /// </summary>
    public sealed class Language
    {
        private readonly List<string> matches;
        private readonly List<string> fonts;

        public string Code { get; }

        /// <summary>The language's name for itself (Español, 日本語), so a player finds theirs in any language.</summary>
        public string Name { get; }

        /// <summary>The locale patterns it is picked for on a device (<c>pt</c>, <c>es-MX</c>), its code among them.</summary>
        public IReadOnlyList<string> Matches => matches;

        public PluralRule Plural { get; }

        /// <summary>The ids of the script fonts it draws in, first first (<see cref="ILocalizationSettings.Fonts"/>).</summary>
        public IReadOnlyList<string> Fonts => fonts;

        /// <summary>The code of the table it inherits keys from, or null; past that chain, every table falls back to the source.</summary>
        public string InheritsCode { get; }

        public StringTable Table { get; }

        /// <summary>
        /// The culture its numbers and dates are written in (<c>1.234</c> in Spanish, <c>1 234</c> in French): its
        /// code's, or the invariant one where the runtime has no data for it.
        /// </summary>
        public CultureInfo Culture { get; }

        public Language(string code, string name, IEnumerable<string> matches, PluralRule plural,
            IEnumerable<string> fonts, string inheritsCode, StringTable table)
        {
            Code = code;
            Name = name;
            this.matches = new List<string>(matches);
            if (!this.matches.Contains(code))
            {
                this.matches.Add(code);
            }

            Plural = plural;
            this.fonts = new List<string>(fonts);
            InheritsCode = inheritsCode;
            Table = table;
            Culture = CultureFor(code);
        }

        public override string ToString()
        {
            return Code;
        }

        private static CultureInfo CultureFor(string code)
        {
            try
            {
                return CultureInfo.GetCultureInfo(code);
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.InvariantCulture;
            }
        }
    }
}

using System.Collections.Generic;

namespace Shared.Localization
{
    /// <summary>
    /// The player's side of the language: what they chose, and what Auto gives their device. The choice is read from
    /// the <see cref="ILanguageStore"/> as this is made and laid on the <see cref="Localizer"/> at once, so the first
    /// text written is in it; it is written back on every change. A kept code no table has any more reads as Auto.
    /// </summary>
    public sealed class LanguageSelection : ILanguageSelection
    {
        private readonly Localizer localizer;
        private readonly ILanguageStore store;
        private readonly Language detected;

        private Language choice;

        public Language Choice => choice;
        public Language Detected => detected;
        public IReadOnlyList<Language> Languages => localizer.Languages;

        /// <param name="deviceLocale">The device's locale tag, from <see cref="DeviceLocale.Tag"/>.</param>
        public LanguageSelection(Localizer localizer, ILanguageStore store, string deviceLocale)
        {
            this.localizer = localizer;
            this.store = store;
            detected = localizer.Set.Match(deviceLocale) ?? localizer.Source;
            choice = localizer.Set.Find(store.Read());
            this.localizer.Use(choice ?? detected);
            LocalizationLog.LogInfo($"Device locale '{deviceLocale}' gives {detected}; writing in {localizer.Language} " +
                                    $"({(choice == null ? "auto" : "chosen")})");
        }

        public void Choose(Language language)
        {
            choice = language;
            store.Write(language?.Code ?? string.Empty);
            localizer.Use(language ?? detected);
        }

        public void Save()
        {
            store.Flush();
        }
    }
}

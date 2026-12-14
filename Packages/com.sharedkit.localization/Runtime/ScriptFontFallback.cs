using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

namespace Shared.Localization
{
    /// <summary>
    /// Draws the scripts the game's own fonts lack (Cyrillic, kana, Han, Hangul): makes a dynamic TMP font from each
    /// <see cref="ILocalizationSettings.Fonts"/> entry. One that serves every face goes at the end of TMP's global
    /// fallback list; one that serves some faces (<see cref="ScriptFont.Faces"/>) goes in those font assets' own
    /// fallback lists, which TMP looks in first, so a heavy menu face can draw Han in a heavy face while a light one
    /// keeps a light one. In each list the current language's fonts (its table's <c>@fonts</c>) come first, so
    /// Japanese kanji are drawn in the Japanese font and not in the Simplified Chinese one. When a language is first
    /// used it renders its table's characters into the atlases at once, so its first line costs no hitch, and logs any
    /// character a list of its fonts lacks. Every language's name goes into its own fonts as it installs, for a
    /// language list, which names each language in its own script's font (<see cref="IScriptFonts"/>).
    /// Each list is swapped for a copy, never edited, and put back on dispose, so play in the Editor never leaves a
    /// runtime font in TMP's settings asset or in a font asset; every font's fallback lookups are forgotten with each
    /// swap.
    /// </summary>
    public sealed class ScriptFontFallback : IScriptFonts, IDisposable
    {
        // Latin, its accents and Vietnamese are the game's own fonts' (and TMP's default font's), never a script font's.
        private const char FirstScriptCharacter = 'Ͱ';
        private const char FirstVietnamese = 'Ḁ';
        private const char LastVietnamese = 'ỿ';

        private readonly ILocalizationSettings settings;
        private readonly ILocalizer localizer;
        private readonly List<Installed> fonts = new();
        private readonly Dictionary<TMP_FontAsset, List<TMP_FontAsset>> originalFaceFallbacks = new();
        private readonly HashSet<Language> filled = new();

        private List<TMP_FontAsset> originalFallbacks;
        private bool installed;

        public ScriptFontFallback(ILocalizationSettings settings, ILocalizer localizer)
        {
            this.settings = settings;
            this.localizer = localizer;
        }

        public TMP_FontAsset FontOf(Language language, TMP_FontAsset face)
        {
            // A face that has the whole name already draws it in its own letters.
            if (face != null && language.Fonts.Count > 0 && face.HasCharacters(language.Name, out List<char> _))
            {
                return null;
            }

            return First(language, face) ?? First(language, null);
        }

        public void Dispose()
        {
            if (!installed)
            {
                return;
            }

            localizer.LanguageChanged -= Use;
            TMP_Settings.fallbackFontAssets = originalFallbacks;
            foreach (var (face, original) in originalFaceFallbacks)
            {
                face.fallbackFontAssetTable = original;
            }

            ForgetFallbackLookups();
            foreach (var font in fonts)
            {
                Object.Destroy(font.Font);
            }

            fonts.Clear();
            originalFaceFallbacks.Clear();
            filled.Clear();
            installed = false;
        }

        /// <summary>Call as the game starts, before any label is written, so none is drawn without them.</summary>
        public void Install()
        {
            if (installed)
            {
                return;
            }

            foreach (var scriptFont in settings.Fonts)
            {
                if (scriptFont?.Font == null)
                {
                    LocalizationLog.LogWarn($"Script font '{scriptFont?.Id}' has no font assigned; its scripts are left to TMP");
                    continue;
                }

                var size = settings.AtlasSize;
                var font = TMP_FontAsset.CreateFontAsset(scriptFont.Font, settings.SamplingPointSize,
                    settings.AtlasPadding, GlyphRenderMode.SDFAA, size, size);
                if (font == null)
                {
                    LocalizationLog.LogError($"Couldn't make a TMP font from {scriptFont.Font.name}; its scripts won't draw");
                    continue;
                }

                font.name = scriptFont.Font.name + " (script fallback)";
                var faces = new List<TMP_FontAsset>();
                foreach (var face in scriptFont.Faces)
                {
                    if (face != null)
                    {
                        faces.Add(face);
                        if (!originalFaceFallbacks.ContainsKey(face))
                        {
                            originalFaceFallbacks.Add(face, face.fallbackFontAssetTable);
                        }
                    }
                }

                fonts.Add(new Installed(scriptFont.Id, font, faces));
            }

            originalFallbacks = TMP_Settings.fallbackFontAssets;
            installed = true;
            foreach (var language in localizer.Languages)
            {
                AddCharacters(language, ScriptCharacters(language.Name));
            }

            localizer.LanguageChanged += Use;
            Use(localizer.Language);
        }

        /// <summary>The characters of a text a script font draws: past Latin and its accents.</summary>
        public static bool IsScriptCharacter(char character)
        {
            return character >= FirstScriptCharacter && (character < FirstVietnamese || character > LastVietnamese);
        }

        private void Use(Language language)
        {
            TMP_Settings.fallbackFontAssets = Fallbacks(language, null, originalFallbacks);
            foreach (var (face, original) in originalFaceFallbacks)
            {
                face.fallbackFontAssetTable = Fallbacks(language, face, original);
            }

            ForgetFallbackLookups();
            if (filled.Add(language))
            {
                Fill(language);
            }
        }

        // A list's own fonts, then the language's that serve it, then the rest that do: a language list names every
        // language in its own.
        private List<TMP_FontAsset> Fallbacks(Language language, TMP_FontAsset face, List<TMP_FontAsset> original)
        {
            var fallbacks = original != null ? new List<TMP_FontAsset>(original) : new List<TMP_FontAsset>();
            foreach (var id in language.Fonts)
            {
                var font = Find(id);
                if (font != null && font.Serves(face) && !fallbacks.Contains(font.Font))
                {
                    fallbacks.Add(font.Font);
                }
            }

            foreach (var font in fonts)
            {
                if (font.Serves(face) && !fallbacks.Contains(font.Font))
                {
                    fallbacks.Add(font.Font);
                }
            }

            return fallbacks;
        }

        // TMP keeps each character it finds in a fallback in the lookup of the label's font, which would go on drawing
        // the last language's forms (Japanese kanji under Chinese), and in the Editor would point at fonts destroyed
        // with play mode; rebuilding a font's lookup from its own characters forgets them.
        private static void ForgetFallbackLookups()
        {
            foreach (var font in UnityEngine.Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                font.ReadFontAssetDefinition();
            }
        }

        private void Fill(Language language)
        {
            var characters = new StringBuilder();
            foreach (var key in language.Table.Keys)
            {
                language.Table.TryGet(key, out var text);
                characters.Append(text);
            }

            AddCharacters(language, ScriptCharacters(characters.ToString()));
        }

        // Each list the language's fonts make, the global one and each face's, takes every character: each goes into
        // the first of the list's fonts that has it, as TMP would look it up.
        private void AddCharacters(Language language, string characters)
        {
            AddCharacters(language, null, characters);
            foreach (var face in originalFaceFallbacks.Keys)
            {
                AddCharacters(language, face, characters);
            }
        }

        private void AddCharacters(Language language, TMP_FontAsset face, string characters)
        {
            var missing = characters;
            var any = false;
            foreach (var id in language.Fonts)
            {
                var font = Find(id);
                if (font == null || !font.Serves(face))
                {
                    continue;
                }

                any = true;
                if (missing.Length > 0)
                {
                    missing = AddTo(font.Font, missing);
                }
            }

            if (any && missing.Length > 0)
            {
                LocalizationLog.LogError(
                    $"No {language.Code} font for {(face != null ? face.name : "every face")} can draw: {missing}");
            }
        }

        // The characters the font still can't draw. TMP's own list of those it didn't add holds every character when
        // it added none, so a font serving two faces would report the second face's characters, already drawn, missing.
        private static string AddTo(TMP_FontAsset font, string characters)
        {
            font.TryAddCharacters(characters, out _);
            if (!font.HasCharacters(characters, out List<char> missing))
            {
                return missing != null ? new string(missing.ToArray()) : characters;
            }

            return string.Empty;
        }

        private TMP_FontAsset First(Language language, TMP_FontAsset face)
        {
            foreach (var id in language.Fonts)
            {
                var font = Find(id);
                if (font != null && font.Serves(face))
                {
                    return font.Font;
                }
            }

            return null;
        }

        private Installed Find(string id)
        {
            foreach (var font in fonts)
            {
                if (string.Equals(font.Id, id, StringComparison.Ordinal))
                {
                    return font;
                }
            }

            return null;
        }

        private static string ScriptCharacters(string text)
        {
            var seen = new HashSet<char>();
            var characters = new StringBuilder();
            foreach (var character in text)
            {
                if (IsScriptCharacter(character) && seen.Add(character))
                {
                    characters.Append(character);
                }
            }

            return characters.ToString();
        }

        // A script font made into a TMP font, and the faces it serves: none for every face.
        private sealed class Installed
        {
            private readonly List<TMP_FontAsset> faces;

            internal string Id { get; }
            internal TMP_FontAsset Font { get; }

            internal Installed(string id, TMP_FontAsset font, List<TMP_FontAsset> faces)
            {
                Id = id;
                Font = font;
                this.faces = faces;
            }

            // Whether it belongs in a list: the global one (face null) takes those that serve every face.
            internal bool Serves(TMP_FontAsset face)
            {
                return face == null ? faces.Count == 0 : faces.Contains(face);
            }
        }
    }
}

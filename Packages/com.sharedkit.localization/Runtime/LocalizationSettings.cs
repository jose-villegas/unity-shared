using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Shared.Localization
{
    /// <summary>Inspector-authored <see cref="ILocalizationSettings"/>.</summary>
    [CreateAssetMenu(menuName = "Shared/Localization Settings", fileName = "LocalizationSettings")]
    public sealed class LocalizationSettings : ScriptableObject, ILocalizationSettings
    {
        [Header("String tables")]
        [Tooltip("Every language's table. The first is the source: every key's text, and what any other table " +
                 "falls back to. A table's header says which language it is.")]
        [SerializeField, FormerlySerializedAs("_tables")] private TextAsset[] tables;

        [Header("Script fonts")]
        [Tooltip("Made into dynamic TMP fonts when the game starts and put in TMP's global fallback list, or in the " +
                 "fallback lists of the faces an entry names, the current language's first, so every font in the " +
                 "game draws the scripts it lacks in them.")]
        [SerializeField, FormerlySerializedAs("_fonts")] private ScriptFont[] fonts;

        [Tooltip("Points each glyph is rendered at in the atlas; near the game's own fonts' keeps the edges as crisp.")]
        [SerializeField, FormerlySerializedAs("_samplingPointSize"), Min(8)] private int samplingPointSize = 72;

        [Tooltip("Atlas pixels around each glyph, as a share of the sampling size near the game's other fonts'.")]
        [SerializeField, FormerlySerializedAs("_atlasPadding"), Min(1)] private int atlasPadding = 7;

        [Tooltip("Each atlas page's width and height; more pages are added as a language needs them.")]
        [SerializeField, FormerlySerializedAs("_atlasSize"), Min(256)] private int atlasSize = 1024;

        public IReadOnlyList<TextAsset> Tables => tables ?? Array.Empty<TextAsset>();
        public IReadOnlyList<ScriptFont> Fonts => fonts ?? Array.Empty<ScriptFont>();
        public int SamplingPointSize => samplingPointSize;
        public int AtlasPadding => atlasPadding;
        public int AtlasSize => atlasSize;
    }
}

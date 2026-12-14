using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace Shared.Localization
{
    /// <summary>
    /// A font for scripts the game's own fonts lack, under the id the tables' <c>@fonts</c> name it by, for every
    /// font in the game or only for some of them (<see cref="Faces"/>).
    /// </summary>
    [Serializable]
    public sealed class ScriptFont
    {
        [Tooltip("The id a table's @fonts line names this font by.")]
        [SerializeField, FormerlySerializedAs("_id")] private string id;

        [Tooltip("The font, best cut to the characters the tables write; its licence must allow bundling it.")]
        [SerializeField, FormerlySerializedAs("_font")] private Font font;

        [Tooltip("The game fonts it draws scripts for, in their own fallback lists, ahead of the fonts that serve " +
                 "every face. Empty: every font, through TMP's global fallback list.")]
        [SerializeField, FormerlySerializedAs("_faces")] private TMP_FontAsset[] faces;

        public string Id => id;
        public Font Font => font;
        public IReadOnlyList<TMP_FontAsset> Faces => faces ?? Array.Empty<TMP_FontAsset>();

        public ScriptFont(string id, Font font, params TMP_FontAsset[] faces)
        {
            this.id = id;
            this.font = font;
            this.faces = faces;
        }
    }
}

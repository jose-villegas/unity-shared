using System;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace Shared.Localization
{
    /// <summary>
    /// The one component every TMP label in a scene or prefab carries, saying where its text comes from
    /// (<see cref="LabelSource"/>). A <see cref="LabelSource.Key"/> label shows its key's text from the string tables
    /// of the <see cref="LocalizerHost"/>'s localizer, written when enabled and again on every language change; an
    /// empty key is left to each instance of the prefab to set as an override. A <see cref="LabelSource.Code"/> label
    /// is written by a script from the tables, and a <see cref="LabelSource.Verbatim"/> one holds no words (a number,
    /// a mark). Out of play the authored text shows. Unless told not to, a worded label shrinks to fit its box (TMP
    /// auto-size, down to <see cref="minScale"/> of its authored size), so a long word in another language never
    /// spills or cuts.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public sealed class LocalizedText : MonoBehaviour
    {
        [Tooltip("Where the label's text comes from.")]
        [SerializeField, FormerlySerializedAs("_source")] private LabelSource source = LabelSource.Key;

        [Tooltip("The string-table key whose text this label shows (Key labels only).")]
        [SerializeField, FormerlySerializedAs("_key")] private string key;

        [Tooltip("Shrink the text to fit its box, rather than spill or cut, when a language's words run long. Off " +
                 "for a label whose size a script sets.")]
        [SerializeField, FormerlySerializedAs("_shrinkToFit")] private bool shrinkToFit = true;

        [Tooltip("The smallest the text shrinks to, as a share of its authored size.")]
        [SerializeField, FormerlySerializedAs("_minScale"), Range(0.3f, 1f)] private float minScale = 0.6f;

        private TMP_Text text;
        private IDisposable watch;

        public LabelSource Source => source;
        public string Key => key;

        private void Awake()
        {
            text = GetComponent<TMP_Text>();
            if (shrinkToFit && source != LabelSource.Verbatim && !text.enableAutoSizing)
            {
                var size = text.fontSize;
                text.fontSizeMax = size;
                text.fontSizeMin = size * minScale;
                text.enableAutoSizing = true;
            }
        }

        private void OnEnable()
        {
            if (source == LabelSource.Key && !string.IsNullOrEmpty(key))
            {
                watch = LocalizerHost.Watch(Write);
            }
        }

        private void OnDisable()
        {
            watch?.Dispose();
            watch = null;
        }

        /// <summary>
        /// Says where the text comes from: for a builder that makes labels, or a script that changes a label's key.
        /// An enabled label with a key writes it at once.
        /// </summary>
        public void Set(LabelSource labelSource, string labelKey = null)
        {
            source = labelSource;
            key = labelSource == LabelSource.Key ? labelKey : null;
            if (isActiveAndEnabled && text != null)
            {
                OnDisable();
                OnEnable();
            }
        }

        private void Write(ILocalizer localizer)
        {
            text.text = localizer.Get(key);
        }
    }
}

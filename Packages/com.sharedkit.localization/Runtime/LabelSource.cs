namespace Shared.Localization
{
    /// <summary>Where a label's text comes from (<see cref="LocalizedText"/>).</summary>
    public enum LabelSource
    {
        /// <summary>A string-table key on the label: fixed text, written in the player's language.</summary>
        Key = 0,

        /// <summary>A script writes it from the string tables (a score line, a status).</summary>
        Code = 1,

        /// <summary>No words to translate: a number, a mark, a symbol.</summary>
        Verbatim = 2
    }
}

using System;
using System.Collections.Generic;
using UnityEngine.Scripting;

namespace Shared.Persistence
{
    /// <summary>The document that <see cref="Settings"/> are stored as.</summary>
    // JsonUtility uses what the linker can't see being used.
    [Serializable]
    [Preserve]
    public sealed class SettingsSave
    {
        [Preserve]
        public List<SettingsEntry> Entries = new();

        [Preserve]
        public SettingsSave()
        {
        }
    }

    /// <summary>One value, written as text so that every number comes back exactly.</summary>
    [Serializable]
    [Preserve]
    public sealed class SettingsEntry
    {
        [Preserve]
        public string Key;

        /// <summary>
        /// <c>int</c>, <c>float</c>, <c>string</c>, or <c>deleted</c> for one that must not come back from an older
        /// store. Any other is of a later version of the package, and is kept.
        /// </summary>
        [Preserve]
        public string Kind;

        [Preserve]
        public string Text;

        [Preserve]
        public SettingsEntry()
        {
        }
    }
}

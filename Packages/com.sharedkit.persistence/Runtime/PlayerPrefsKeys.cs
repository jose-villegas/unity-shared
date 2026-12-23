using UnityEngine;

namespace Shared.Persistence
{
    /// <summary>
    /// The settings an earlier build kept in <see cref="PlayerPrefs"/>, one key each, for <see cref="Settings"/> to start
    /// from. Only reads.
    /// </summary>
    public sealed class PlayerPrefsKeys : ISettingsReader
    {
        public bool Has(string key)
        {
            return PlayerPrefs.HasKey(key);
        }

        public int GetInt(string key, int fallback)
        {
            return PlayerPrefs.GetInt(key, fallback);
        }

        public float GetFloat(string key, float fallback)
        {
            return PlayerPrefs.GetFloat(key, fallback);
        }

        public string GetString(string key, string fallback)
        {
            return PlayerPrefs.GetString(key, fallback);
        }
    }
}

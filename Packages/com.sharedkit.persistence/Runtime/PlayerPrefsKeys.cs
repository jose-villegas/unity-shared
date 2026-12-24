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
            RealStore.Check("PlayerPrefs");
            return PlayerPrefs.HasKey(key);
        }

        public int GetInt(string key, int fallback)
        {
            RealStore.Check("PlayerPrefs");
            return PlayerPrefs.GetInt(key, fallback);
        }

        public float GetFloat(string key, float fallback)
        {
            RealStore.Check("PlayerPrefs");
            return PlayerPrefs.GetFloat(key, fallback);
        }

        public string GetString(string key, string fallback)
        {
            RealStore.Check("PlayerPrefs");
            return PlayerPrefs.GetString(key, fallback);
        }
    }
}

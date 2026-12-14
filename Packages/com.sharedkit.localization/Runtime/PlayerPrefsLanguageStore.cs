using UnityEngine;

namespace Shared.Localization
{
    /// <summary><see cref="ILanguageStore"/> as one string in <c>PlayerPrefs</c>, under the game's key: the chosen language's code.</summary>
    public sealed class PlayerPrefsLanguageStore : ILanguageStore
    {
        private readonly string key;

        public PlayerPrefsLanguageStore(string key)
        {
            this.key = key;
        }

        public string Read()
        {
            return PlayerPrefs.GetString(key, string.Empty);
        }

        public void Write(string code)
        {
            PlayerPrefs.SetString(key, code ?? string.Empty);
        }

        public void Flush()
        {
            PlayerPrefs.Save();
        }
    }
}

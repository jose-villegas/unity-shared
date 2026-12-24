using System.Text;
using UnityEngine;

namespace Shared.Persistence
{
    /// <summary>
    /// JSON by Unity's <see cref="JsonUtility"/>, with its rules: serializable classes and their fields, no
    /// dictionaries, and no derived types in a list of their base. It changes the last digits of some doubles: keep one
    /// that must come back exactly as a long, by <see cref="System.BitConverter.DoubleToInt64Bits"/>.
    /// </summary>
    public sealed class JsonSaveFormat : ISaveFormat
    {
        // Throws on what isn't UTF-8 instead of putting question marks in someone's save.
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        public string Name => "json";

        public byte[] Write<T>(T value) where T : class
        {
            return Utf8.GetBytes(JsonUtility.ToJson(value));
        }

        public T Read<T>(byte[] bytes) where T : class
        {
            return JsonUtility.FromJson<T>(Utf8.GetString(bytes));
        }
    }
}

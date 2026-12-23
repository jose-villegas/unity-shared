using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>Values under keys, read without waiting. One of another kind than asked for gives the fallback.</summary>
    public interface ISettingsReader
    {
        bool Has(string key);

        int GetInt(string key, int fallback);

        float GetFloat(string key, float fallback);

        string GetString(string key, string fallback);
    }

    /// <summary>What the player chose. Changes count at once and are kept once <see cref="SaveAsync"/> says so.</summary>
    public interface ISettings : ISettingsReader
    {
        void SetInt(string key, int value);

        void SetFloat(string key, float value);

        void SetString(string key, string value);

        void Delete(string key);

        /// <summary>Stores all of them, as <see cref="ISaveDocument{T}.SaveAsync"/> does.</summary>
        Task<SaveAnswer<SettingsSave>> SaveAsync(CancellationToken ct = default);
    }
}

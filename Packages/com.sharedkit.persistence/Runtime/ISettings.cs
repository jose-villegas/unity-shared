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

    /// <summary>
    /// Settings for the one place in a game that opens them and decides what to do about an answer. Everyone else gets
    /// <see cref="ISettings"/> or <see cref="ISettingsReader"/> of it.
    /// </summary>
    public interface ISettingsDocument : ISettings
    {
        /// <summary>
        /// The answer to the last load that brought the settings or found none, the one by <c>OpenAsync</c> included. As
        /// long as there was none it is the last load's: unless it is <see cref="SaveStatus.Done"/> or
        /// <see cref="SaveStatus.Missing"/>, the settings are not known, and every one gives its older value or its
        /// fallback. Playing on like that is up to the game. A later load that fails is only told by its own answer.
        /// </summary>
        SaveAnswer<SettingsSave> Opened { get; }

        /// <summary>
        /// Loads them again. What is stored takes the place of all values, those set since and not saved too. Any answer
        /// but <see cref="SaveStatus.Done"/> and <see cref="SaveStatus.Missing"/> changes nothing, and neither does a load
        /// that was cancelled. A save asked for meanwhile waits, and gets <see cref="SaveStatus.Conflict"/> if the load took
        /// the place of what it was to store. <see cref="ISaves.FlushAsync"/> doesn't know of it while it waits.
        /// </summary>
        Task<SaveAnswer<SettingsSave>> LoadAsync(CancellationToken ct = default);

        /// <summary>
        /// Goes on with the state an answer brought: the one stored after <see cref="SaveStatus.Conflict"/> or
        /// <see cref="SaveStatus.Refused"/>, the one before after <see cref="SaveStatus.Unreadable"/>. What was set since
        /// and not stored is gone, so set again what the player just chose. False if the answer brought no state; the
        /// next save then asks again.
        /// </summary>
        /// <remarks>
        /// Changes nothing, and is true, for an answer from before the last <see cref="Take"/>, <see cref="Keep"/> or
        /// load: two saves may get the same one, and the second must not undo what followed the first.
        /// </remarks>
        bool Take(SaveAnswer<SettingsSave> answer);

        /// <summary>
        /// Goes on with the values here: the next save replaces everything the answer brought, also the settings that were
        /// not touched here. Throws for an answer that is unreadable or of a newer version, which has to be set aside.
        /// </summary>
        /// <returns>
        /// False, and what is stored stays, if it was never seen, as after <see cref="Opened"/> said
        /// <see cref="SaveStatus.Offline"/>: the values here are then only those set since. <see cref="Take"/> the answer
        /// and set those again. The same if a load has taken their place already, and if the answer brought no state.
        /// </returns>
        bool Keep(SaveAnswer<SettingsSave> answer);

        /// <summary>
        /// Moves an unreadable document away, as <see cref="ISaveDocument{T}.SetAsideAsync"/> does. The values here stay. A
        /// save asked for meanwhile waits, as during a load.
        /// </summary>
        Task<SaveAnswer<SettingsSave>> SetAsideAsync(CancellationToken ct = default);
    }
}

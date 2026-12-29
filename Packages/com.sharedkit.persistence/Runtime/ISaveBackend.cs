using System;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>How a backend may be called.</summary>
    [Flags]
    public enum BackendTraits
    {
        /// <summary>Called from the thread the game calls from; answers when it can, as a server does.</summary>
        None = 0,

        /// <summary>Every task is complete when the call returns.</summary>
        Inline = 1,

        /// <summary>May be called from any thread. Only looked at together with <see cref="Inline"/>.</summary>
        AnyThread = 2
    }

    /// <summary>
    /// Where saves are kept: bytes under a name, each state of them with a revision. A write names the revision it
    /// follows, and is carried out only if that is still the one stored. The backend knows nothing of types or
    /// versions.
    /// <para>
    /// One with accounts belongs to one of them for as long as it lives; for another player, make another. Names have
    /// up to 128 lower-case letters, digits, '.', '-' and '_'.
    /// </para>
    /// <para>
    /// It answers with a <see cref="SaveStatus"/> rather than an exception, and within a time of its own choosing:
    /// only it knows whether a request had left (<see cref="SaveStatus.NoAnswer"/>) or not
    /// (<see cref="SaveStatus.Offline"/>). A write is stored whole or not at all. The contract tests in
    /// <c>Shared.Persistence.Testing</c> check this for any backend.
    /// </para>
    /// </summary>
    public interface ISaveBackend
    {
        BackendTraits Traits { get; }

        /// <summary>
        /// <see cref="SaveStatus.Done"/> with the bytes and their revision, or <see cref="SaveStatus.Missing"/>, only
        /// when it is certain that nothing is stored. An <see cref="SaveStatus.Unreadable"/> save comes with its
        /// revision and the bytes as they are.
        /// </summary>
        /// <param name="older">The state before the current one, for a backend that keeps it; else Missing.</param>
        Task<BackendAnswer> ReadAsync(string name, bool older);

        /// <summary>
        /// Stores <paramref name="bytes"/> if the revision stored is <paramref name="expected"/>, or if nothing is
        /// stored and it is null. Else <see cref="SaveStatus.Conflict"/>.
        /// </summary>
        /// <returns><see cref="SaveStatus.Done"/> with the new revision.</returns>
        Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected);

        /// <summary>
        /// Removes the save, its older state too, if the revision stored is <paramref name="expected"/>. An unreadable
        /// one can be removed like any other.
        /// </summary>
        Task<BackendAnswer> DeleteAsync(string name, string expected);

        /// <summary>The names stored that start with <paramref name="prefix"/>, in ordinal order.</summary>
        Task<SaveList> ListAsync(string prefix);
    }

    /// <summary>
    /// For a store that itself notices damage and takes no write then, or that writes over the older state in place.
    /// Over any other, what the game gave up is replaced by an ordinary write.
    /// </summary>
    internal interface IReplacingBackend
    {
        /// <summary>
        /// Writes in place of <paramref name="expected"/>, which the game cannot read, if that is still what is stored.
        /// </summary>
        /// <param name="keepsOlder">
        /// The state before can be read. It stays, and is what is stored if this write fails or is cut off.
        /// </param>
        Task<BackendAnswer> ReplaceAsync(string name, byte[] bytes, string expected, bool keepsOlder);
    }
}

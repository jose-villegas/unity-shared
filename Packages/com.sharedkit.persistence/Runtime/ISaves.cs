using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>
    /// A game's saves, as documents. <see cref="Saves"/> over a backend is the one there is. Call it from the main
    /// thread.
    /// </summary>
    public interface ISaves
    {
        /// <summary>The document of a type. Opened again, it is the same one.</summary>
        ISaveDocument<T> Open<T>(SaveType<T> type) where T : class;

        /// <summary>The names of the saves that start with <paramref name="prefix"/>.</summary>
        Task<SaveList> ListAsync(string prefix, CancellationToken ct = default);

        /// <summary>
        /// Done once everything asked for so far has its answer. For when the app goes away: over a backend that is
        /// <see cref="BackendTraits.Inline"/> it does the work itself and has finished when it returns. Over a server
        /// it can only be waited for.
        /// </summary>
        Task FlushAsync();
    }
}

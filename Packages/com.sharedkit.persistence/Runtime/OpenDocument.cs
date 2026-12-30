using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>A document whatever its type, for <see cref="Saves"/> to keep.</summary>
    internal abstract class OpenDocument
    {
        /// <summary>In the name of every save that was set aside.</summary>
        internal const string Kept = ".kept-";

        internal abstract int Version { get; }

        internal abstract Task FlushAsync();

        internal static bool CanUseWorker(ISaveBackend backend)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // The web has no threads.
            return false;
#else
            const BackendTraits needed = BackendTraits.Inline | BackendTraits.AnyThread;
            return (backend.Traits & needed) == needed;
#endif
        }
    }
}

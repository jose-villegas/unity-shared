using System;

namespace Shared.Persistence
{
    /// <summary>What became of a request to a document.</summary>
    public sealed class SaveAnswer<T> where T : class
    {
        private readonly Saved<T> current;

        public SaveStatus Status { get; }

        /// <summary>Why, for a log.</summary>
        public string Detail { get; }

        /// <summary>
        /// Whether it is certain that nothing is stored. Without this and without a current state, what is stored is
        /// not known: no reason to begin from nothing.
        /// </summary>
        public bool NothingStored { get; }

        public SaveAnswer(SaveStatus status, Saved<T> current = null, bool nothingStored = false, string detail = null)
        {
            if (current != null && nothingStored)
            {
                throw new ArgumentException("A state is stored or it isn't.", nameof(nothingStored));
            }

            Status = status;
            this.current = current;
            NothingStored = nothingStored;
            Detail = detail;
        }

        /// <summary>
        /// The state that is stored, if the answer brings it: after <see cref="SaveStatus.Done"/>, and after
        /// <see cref="SaveStatus.Refused"/> and <see cref="SaveStatus.Conflict"/> where it could be read. With
        /// <see cref="SaveStatus.Unreadable"/> it is the state before, which nothing counts on until the game saves it.
        /// </summary>
        public bool TryGetCurrent(out Saved<T> state)
        {
            state = current;
            return state != null;
        }
    }
}

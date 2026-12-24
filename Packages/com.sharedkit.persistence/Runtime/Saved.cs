using System;

namespace Shared.Persistence
{
    /// <summary>A stored state of a document.</summary>
    public sealed class Saved<T> where T : class
    {
        public T Value { get; }

        /// <summary>The backend's mark of this state.</summary>
        public string Revision { get; }

        /// <summary>When it was saved, by the clock of the device that did: to show, not to compare.</summary>
        public DateTime SavedAtUtc { get; }

        public Saved(T value, string revision, DateTime savedAtUtc = default)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
            Revision = revision ?? throw new ArgumentNullException(nameof(revision));
            SavedAtUtc = savedAtUtc;
        }
    }
}

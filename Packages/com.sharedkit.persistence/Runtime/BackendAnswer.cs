namespace Shared.Persistence
{
    /// <summary>What a backend says to a request.</summary>
    public readonly struct BackendAnswer
    {
        public SaveStatus Status { get; }

        /// <summary>What was read.</summary>
        public byte[] Bytes { get; }

        /// <summary>
        /// The mark of a stored state, which only the backend understands. Never the same for two different states of
        /// one name, not even after it was deleted or in another player's account.
        /// </summary>
        public string Revision { get; }

        /// <summary>Why, for a log.</summary>
        public string Detail { get; }

        public BackendAnswer(SaveStatus status, byte[] bytes = null, string revision = null, string detail = null)
        {
            Status = status;
            Bytes = bytes;
            Revision = revision;
            Detail = detail;
        }
    }
}

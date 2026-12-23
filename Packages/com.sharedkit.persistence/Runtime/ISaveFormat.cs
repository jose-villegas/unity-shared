namespace Shared.Persistence
{
    /// <summary>
    /// Turns a document into bytes and back. Called from any thread. What it throws is caught: the save isn't written,
    /// or counts as unreadable.
    /// </summary>
    public interface ISaveFormat
    {
        /// <summary>Kept in each save, so that one written in another format is recognised: up to 32 ASCII characters, no spaces.</summary>
        string Name { get; }

        byte[] Write<T>(T value) where T : class;

        T Read<T>(byte[] bytes) where T : class;
    }
}

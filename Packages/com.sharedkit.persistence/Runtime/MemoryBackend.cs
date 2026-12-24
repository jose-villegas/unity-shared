using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>Keeps saves for as long as it lives: for tests, and for a build that should leave nothing behind.</summary>
    public sealed class MemoryBackend : ISaveBackend
    {
        private readonly object gate = new();
        private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
        // Two stores must not take each other's revisions for their own.
        private readonly string mark = Guid.NewGuid().ToString("N").Substring(0, 8) + "-";
        private long lastRevision;

        public BackendTraits Traits => BackendTraits.Inline;

        public Task<BackendAnswer> ReadAsync(string name, bool older)
        {
            lock (gate)
            {
                entries.TryGetValue(name, out var entry);
                var state = older ? entry?.Older : entry;
                return Answer(state == null
                    ? new BackendAnswer(SaveStatus.Missing)
                    : new BackendAnswer(SaveStatus.Done, (byte[])state.Bytes.Clone(), state.Revision));
            }
        }

        public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
        {
            lock (gate)
            {
                entries.TryGetValue(name, out var stored);
                if (stored?.Revision != expected)
                {
                    return Answer(new BackendAnswer(SaveStatus.Conflict));
                }

                // One older state is enough; a chain of them would grow for ever.
                var older = stored == null ? null : new Entry(stored.Bytes, stored.Revision, null);
                var revision = mark + (++lastRevision).ToString(CultureInfo.InvariantCulture);
                entries[name] = new Entry((byte[])bytes.Clone(), revision, older);
                return Answer(new BackendAnswer(SaveStatus.Done, revision: revision));
            }
        }

        public Task<BackendAnswer> DeleteAsync(string name, string expected)
        {
            lock (gate)
            {
                if (!entries.TryGetValue(name, out var stored))
                {
                    return Answer(new BackendAnswer(SaveStatus.Missing));
                }

                if (stored.Revision != expected)
                {
                    return Answer(new BackendAnswer(SaveStatus.Conflict));
                }

                entries.Remove(name);
                return Answer(new BackendAnswer(SaveStatus.Done));
            }
        }

        public Task<SaveList> ListAsync(string prefix)
        {
            lock (gate)
            {
                var names = entries.Keys
                    .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToArray();
                return Task.FromResult(new SaveList(SaveStatus.Done, names));
            }
        }

        private static Task<BackendAnswer> Answer(BackendAnswer answer)
        {
            return Task.FromResult(answer);
        }

        private sealed class Entry
        {
            internal readonly byte[] Bytes;
            internal readonly string Revision;
            internal readonly Entry Older;

            internal Entry(byte[] bytes, string revision, Entry older)
            {
                Bytes = bytes;
                Revision = revision;
                Older = older;
            }
        }
    }
}

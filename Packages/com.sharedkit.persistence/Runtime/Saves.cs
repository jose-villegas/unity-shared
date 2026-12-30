using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>
    /// <see cref="ISaves"/> over any backend. One for each backend, kept for as long as it is played on: it knows what
    /// the game has seen. That is worth nothing in another player's account, so after changing it the game makes a new
    /// backend, a new one of these, and opens its documents again.
    /// </summary>
    public sealed class Saves : ISaves
    {
        private const int LongestFormatName = 32;

        private readonly ISaveBackend backend;
        private readonly ISaveFormat format;
        private readonly Dictionary<string, OpenDocument> open = new(StringComparer.Ordinal);

        /// <param name="format">What the documents are written in; <see cref="JsonSaveFormat"/> if null.</param>
        public Saves(ISaveBackend backend, ISaveFormat format = null)
        {
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
            this.format = format ?? new JsonSaveFormat();

            // It is a word in the first line of every save.
            var name = this.format.Name;
            if (string.IsNullOrEmpty(name) || name.Length > LongestFormatName || name.Any(letter => letter <= ' ' || letter > '~'))
            {
                throw new ArgumentException($"\"{name}\" is no name for a format.", nameof(format));
            }
        }

        public ISaveDocument<T> Open<T>(SaveType<T> type) where T : class
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            if (!open.TryGetValue(type.Name, out var document))
            {
                document = new SaveDocument<T>(backend, format, type);
                open.Add(type.Name, document);
            }

            // Two documents of one name would each take the other's saves for someone else's.
            return document is SaveDocument<T> same && same.Version == type.Version
                ? same
                : throw new InvalidOperationException($"\"{type.Name}\" is open as another type.");
        }

        public Task<SaveList> ListAsync(string prefix, CancellationToken ct = default)
        {
            return Ask(prefix, false, ct);
        }

        public Task<SaveList> ListOnWorkerAsync(string prefix, CancellationToken ct = default)
        {
            return Ask(prefix, OpenDocument.CanUseWorker(backend), ct);
        }

        public async Task FlushAsync()
        {
            // All of them first: what is asked for from here on is not waited for.
            foreach (var flush in open.Values.Select(document => document.FlushAsync()).ToArray())
            {
                await flush;
            }
        }

        private Task<SaveList> Ask(string prefix, bool onWorker, CancellationToken ct)
        {
            if (prefix == null)
            {
                throw new ArgumentNullException(nameof(prefix));
            }

            if (ct.IsCancellationRequested)
            {
                return Task.FromCanceled<SaveList>(ct);
            }

            var list = new Pending<SaveList>();
            var answer = list.Wait(ct);
            if (onWorker)
            {
                Task.Run(() => List(prefix, list));
            }
            else
            {
                _ = List(prefix, list);
            }

            return answer;
        }

        private async Task List(string prefix, Pending<SaveList> list)
        {
            SaveList answer;
            try
            {
                answer = await backend.ListAsync(prefix);
            }
            catch (Exception problem)
            {
                answer = new SaveList(SaveStatus.Failed, detail: problem.Message);
            }

            list.Finish(answer);
        }
    }
}

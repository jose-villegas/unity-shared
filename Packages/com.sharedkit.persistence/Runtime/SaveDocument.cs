using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>
    /// Carries out the requests to one document, one after another. Requests to a backend on the device run through on
    /// the thread that takes them up: the caller's, or a worker's for an ordinary save and a load that asks for one.
    /// </summary>
    internal sealed class SaveDocument<T> : OpenDocument, ISaveDocument<T> where T : class
    {
        private readonly ISaveBackend backend;
        private readonly ISaveFormat format;
        private readonly SaveType<T> type;
        private readonly bool inline;
        private readonly bool hasWorker;

        // Guards the queue; never held while anything runs.
        private readonly object queueGate = new();
        private readonly List<Request> waiting = new();
        private Request underWay;
        private bool pumping;

        // Held by the thread that runs requests to an inline backend.
        private readonly object runGate = new();

        // What the game knows of. Only the request under way touches these.
        private bool known;
        private long clock;
        private long knownSince;
        private long heldSince;
        private string basis;
        private SaveAnswer<T> unseen;

        // What a delete may remove: the state the game knows of, or an unreadable one once the game was told of it.
        private string removable;
        private string unreadable;
        private readonly HashSet<string> unanswered = new();

        // The basis is one that the game gave up, and the state before it, which is stored again if replacing it fails.
        // That one is kept if the game can read it.
        private bool replacing;
        private bool keepsFallback;
        private string fallback;
        private string beforeUnreadable;

        // Where a save that couldn't be set aside to the end was going to.
        private string asideName;

        private enum Kind
        {
            Load,
            Save,
            Delete,
            SetAside,
            Rebase
        }

        internal override int Version => type.Version;

        internal SaveDocument(ISaveBackend backend, ISaveFormat format, SaveType<T> type)
        {
            this.backend = backend;
            this.format = format;
            this.type = type;
            inline = (backend.Traits & BackendTraits.Inline) != 0;
            hasWorker = CanUseWorker(backend);
        }

        public Task<SaveAnswer<T>> LoadAsync(CancellationToken ct = default)
        {
            return Ask(Kind.Load, null, ct);
        }

        public Task<SaveAnswer<T>> LoadOnWorkerAsync(CancellationToken ct = default)
        {
            return Ask(Kind.Load, null, ct, hasWorker);
        }

        public Task<SaveAnswer<T>> SaveAsync(T whole, CancellationToken ct = default)
        {
            return Ask(Kind.Save, whole ?? throw new ArgumentNullException(nameof(whole)), ct, hasWorker);
        }

        public Task<SaveAnswer<T>> DeleteAsync(CancellationToken ct = default)
        {
            return Ask(Kind.Delete, null, ct);
        }

        public Task<SaveAnswer<T>> SetAsideAsync(CancellationToken ct = default)
        {
            return Ask(Kind.SetAside, null, ct);
        }

        public void GiveUp(SaveAnswer<T> seen)
        {
            if (seen == null)
            {
                throw new ArgumentNullException(nameof(seen));
            }

            if (!IsKept(seen.Status))
            {
                throw new ArgumentException("Only what can't be read is given up.", nameof(seen));
            }

            Enqueue(new Request(Kind.Rebase) { Seen = seen, IsGivenUp = true }, default, out _);
        }

        public void Rebase(SaveAnswer<T> seen)
        {
            if (seen == null)
            {
                throw new ArgumentNullException(nameof(seen));
            }

            if (IsKept(seen.Status))
            {
                throw new ArgumentException("What can't be read is given up, set aside or deleted.", nameof(seen));
            }

            Enqueue(new Request(Kind.Rebase) { Seen = seen }, default, out _);
        }

        public void Rebase(Saved<T> seen)
        {
            Enqueue(new Request(Kind.Rebase) { State = seen ?? throw new ArgumentNullException(nameof(seen)) }, default, out _);
        }

        internal override Task FlushAsync()
        {
            if (inline)
            {
                Drain();
                return Task.CompletedTask;
            }

            // They are carried out in order, so the last one is done when all are. A Rebase waits for the next request.
            lock (queueGate)
            {
                var last = waiting.LastOrDefault(request => request.Kind != Kind.Rebase) ?? underWay;
                return last == null ? Task.CompletedTask : last.Answer.Task;
            }
        }

        private Task<SaveAnswer<T>> Ask(Kind kind, T value, CancellationToken ct, bool onWorker = false)
        {
            if (ct.IsCancellationRequested)
            {
                return Task.FromCanceled<SaveAnswer<T>>(ct);
            }

            var answer = Enqueue(new Request(kind) { Value = value }, ct, out var asked);
            if (!inline)
            {
                _ = PumpAsync();
            }
            else if (onWorker)
            {
                Task.Run(Drain);
            }
            else
            {
                Drain();
            }

            var told = TellAsync(answer, asked);

            // A save that a worker makes has to be complete after a flush, when the game's code may not run any more.
            return onWorker && kind == Kind.Save ? answer : told;
        }

        /// <summary>
        /// Runs right before the game's own code behind its await. Until then, a frame later or never if the wait was
        /// cancelled, requests go out with what the game knew before, and the backend tells if that is no longer stored.
        /// </summary>
        private async Task<SaveAnswer<T>> TellAsync(Task<SaveAnswer<T>> asked, Request request)
        {
            var answer = await asked;

            // Missing after setting aside: an earlier try went through, and its answer was lost.
            var isLoaded = (request.Kind == Kind.Load && answer.Status == SaveStatus.Done)
                || ((request.Kind == Kind.Load || request.Kind == Kind.SetAside) && answer.Status == SaveStatus.Missing);
            if (isLoaded || IsKept(answer.Status))
            {
                _ = Enqueue(new Request(Kind.Rebase) { Load = isLoaded ? request : null, Seen = answer }, default, out _);
            }

            return answer;
        }

        /// <param name="taken">The one that is carried out: this, or the waiting one it was added to.</param>
        private Task<SaveAnswer<T>> Enqueue(Request request, CancellationToken ct, out Request taken)
        {
            lock (queueGate)
            {
                var last = waiting.Count > 0 ? waiting[waiting.Count - 1] : null;
                if (last != null && last.Kind == request.Kind && request.Kind != Kind.Rebase)
                {
                    // First what may throw, on a token whose source is disposed: then nothing was asked for.
                    var shared = last.Answer.Wait(ct);
                    last.Value = request.Value;
                    taken = last;
                    return shared;
                }

                var answer = request.Answer.Wait(ct);
                waiting.Add(request);
                taken = request;
                return answer;
            }
        }

        private bool TryTakeNext(out Request request)
        {
            lock (queueGate)
            {
                underWay = request = waiting.Count > 0 ? waiting[0] : null;
                if (request == null)
                {
                    pumping = false;
                    return false;
                }

                waiting.RemoveAt(0);
                return true;
            }
        }

        private void Drain()
        {
            lock (runGate)
            {
                while (TryTakeNext(out var request))
                {
                    // Complete already: BackendCall sees to it.
                    request.Answer.Finish(RunAsync(request).GetAwaiter().GetResult());
                }
            }
        }

        private async Task PumpAsync()
        {
            lock (queueGate)
            {
                if (pumping)
                {
                    return;
                }

                pumping = true;
            }

            while (TryTakeNext(out var request))
            {
                request.Answer.Finish(await RunAsync(request));
            }
        }

        private async Task<SaveAnswer<T>> RunAsync(Request request)
        {
            try
            {
                switch (request.Kind)
                {
                    case Kind.Load:
                        return await RunLoadAsync(request);
                    case Kind.Save:
                        return await RunSaveAsync(request.Value);
                    case Kind.Delete:
                        return await RunDeleteAsync();
                    case Kind.SetAside:
                        return await RunSetAsideAsync(request);
                    default:
                        RunRebase(request);
                        return null;
                }
            }
            catch (Exception problem)
            {
                return new SaveAnswer<T>(SaveStatus.Failed, detail: problem.Message);
            }
        }

        private async Task<SaveAnswer<T>> RunLoadAsync(Request request)
        {
            var read = await ReadAsync(false);
            request.Arrived = ++clock;
            switch (read.Status)
            {
                case SaveStatus.Done:
                    return new SaveAnswer<T>(SaveStatus.Done, read.State);
                case SaveStatus.Missing:
                    return new SaveAnswer<T>(SaveStatus.Missing, nothingStored: true);
                case SaveStatus.Unreadable:
                case SaveStatus.NewerVersion:
                    return await HoldAsync(read.Status, read, null);
                default:
                    return new SaveAnswer<T>(read.Status, detail: read.Detail);
            }
        }

        private async Task<SaveAnswer<T>> RunSaveAsync(T value)
        {
            if (unseen != null)
            {
                return unseen;
            }

            var problem = type.FindProblem(value);
            if (problem != null)
            {
                return new SaveAnswer<T>(SaveStatus.Failed, detail: problem);
            }

            var envelope = new SaveEnvelope(format.Name, type.Version, Guid.NewGuid().ToString("N"), DateTime.UtcNow);
            var bytes = envelope.Wrap(format.Write(value));
            while (true)
            {
                var answer = await BackendCall(() => replacing && backend is IReplacingBackend store
                    ? store.ReplaceAsync(type.Name, bytes, basis, keepsFallback)
                    : backend.WriteAsync(type.Name, bytes, basis), SaveStatus.NoAnswer);
                switch (answer.Status)
                {
                    case SaveStatus.Done:
                        Know(answer.Revision);
                        return new SaveAnswer<T>(SaveStatus.Done, new Saved<T>(value, basis, envelope.SavedAtUtc));
                    case SaveStatus.Refused:
                    case SaveStatus.Conflict:
                    case SaveStatus.Unreadable:
                    case SaveStatus.NewerVersion:
                        var read = await ReadAsync(false);
                        if (answer.Status == SaveStatus.Conflict && (IsOwn(read) || IsFallback(read)))
                        {
                            continue;
                        }

                        return await HoldAsync(answer.Status, read, answer.Detail);
                    case SaveStatus.NoAnswer:
                    case SaveStatus.Failed:
                        // It may be stored all the same.
                        unanswered.Add(envelope.Id);
                        break;
                }

                return new SaveAnswer<T>(answer.Status, detail: answer.Detail);
            }
        }

        private async Task<SaveAnswer<T>> RunDeleteAsync()
        {
            if (unseen != null && !IsKept(unseen.Status))
            {
                return unseen;
            }

            var expected = removable;
            if (!known)
            {
                var stored = await ReadAsync(false);
                if (stored.Status != SaveStatus.Done && stored.Status != SaveStatus.Missing && !IsKept(stored.Status))
                {
                    return new SaveAnswer<T>(stored.Status, detail: stored.Detail);
                }

                expected = stored.Revision;
            }

            while (true)
            {
                var answer = await BackendCall(() => backend.DeleteAsync(type.Name, expected), SaveStatus.NoAnswer);
                switch (answer.Status)
                {
                    case SaveStatus.Done:
                    case SaveStatus.Missing:
                        Know(null);
                        return new SaveAnswer<T>(answer.Status, nothingStored: true);
                    case SaveStatus.Refused:
                    case SaveStatus.Conflict:
                        var read = await ReadAsync(false);
                        if (answer.Status == SaveStatus.Conflict && IsOwn(read))
                        {
                            expected = read.Revision;
                            continue;
                        }

                        return await HoldAsync(answer.Status, read, answer.Detail);
                    default:
                        return new SaveAnswer<T>(answer.Status, detail: answer.Detail);
                }
            }
        }

        private async Task<SaveAnswer<T>> RunSetAsideAsync(Request request)
        {
            var read = await ReadAsync(false);
            request.Arrived = ++clock;
            if (!IsKept(read.Status))
            {
                return read.Status == SaveStatus.Done
                    ? await HoldAsync(SaveStatus.Conflict, read, "It can be read.")
                    : new SaveAnswer<T>(read.Status, nothingStored: read.Status == SaveStatus.Missing, detail: read.Detail);
            }

            if (read.Bytes == null)
            {
                return new SaveAnswer<T>(SaveStatus.Failed, detail: "The backend didn't bring what it can't read.");
            }

            // Deleting takes the state before with it, and that may be the last good one.
            var before = await ReadAsync(true);
            if (before.Status != SaveStatus.Missing && before.Bytes == null)
            {
                return new SaveAnswer<T>(IsKept(before.Status) ? SaveStatus.Failed : before.Status,
                    detail: ProblemBefore(before));
            }

            var name = asideName ?? NewAsideName();
            var kept = await KeepBothAsync(name, before.Bytes, read.Bytes);
            if (kept.Status == SaveStatus.Conflict || IsKept(kept.Status))
            {
                // What the last try left there is of another save, or damaged by now.
                name = NewAsideName();
                kept = await KeepBothAsync(name, before.Bytes, read.Bytes);
            }

            asideName = name;
            if (kept.Status != SaveStatus.Done)
            {
                return new SaveAnswer<T>(kept.Status, detail: kept.Detail);
            }

            var removed = await BackendCall(() => backend.DeleteAsync(type.Name, read.Revision), SaveStatus.NoAnswer);
            switch (removed.Status)
            {
                case SaveStatus.Done:
                case SaveStatus.Missing:
                    Know(null);
                    asideName = null;
                    return new SaveAnswer<T>(SaveStatus.Done, nothingStored: true, detail: name);
                case SaveStatus.Conflict:
                    return await HoldAsync(removed.Status, await ReadAsync(false), removed.Detail);
                default:
                    return new SaveAnswer<T>(removed.Status, detail: removed.Detail);
            }
        }

        private string NewAsideName()
        {
            // One that was set aside before gets another name of the same length, not a longer one each time.
            var at = type.Name.IndexOf(Kept, StringComparison.Ordinal);
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}{2:yyyyMMddHHmmss}-{3}",
                at < 0 ? type.Name : type.Name.Substring(0, at), Kept, DateTime.UtcNow,
                Guid.NewGuid().ToString("N").Substring(0, 8));
        }

        private async Task<BackendAnswer> KeepBothAsync(string name, byte[] older, byte[] bytes)
        {
            var kept = older == null ? new BackendAnswer(SaveStatus.Done) : await KeepAsync(name + "-older", older);
            return kept.Status == SaveStatus.Done ? await KeepAsync(name, bytes) : kept;
        }

        // Done as well if the same is there already, from a try before this one.
        private async Task<BackendAnswer> KeepAsync(string name, byte[] bytes)
        {
            var written = await BackendCall(() => backend.WriteAsync(name, bytes, null), SaveStatus.NoAnswer);
            if (written.Status != SaveStatus.Conflict)
            {
                return written;
            }

            var stored = await BackendCall(() => backend.ReadAsync(name, false), SaveStatus.Failed);
            var isOther = stored.Status == SaveStatus.Done ? !stored.Bytes.SequenceEqual(bytes) : IsKept(stored.Status);
            return isOther ? written : stored;
        }

        private void RunRebase(Request request)
        {
            if (request.State != null)
            {
                Know(request.State.Revision);
                return;
            }

            if (request.Load != null)
            {
                // The game's own save, its word on another answer or a later load may be newer than what this one found.
                if (request.Load.Arrived > knownSince)
                {
                    // So may an answer that holds the saves back: the game has yet to see that one.
                    var held = request.Load.Arrived < heldSince ? unseen : null;
                    Know(request.Seen.TryGetCurrent(out var loaded) ? loaded.Revision : null);
                    knownSince = request.Load.Arrived;
                    unseen = held;
                }

                return;
            }

            if (IsKept(request.Seen.Status))
            {
                // Another may be there by now. Then a delete finds that one, and not whatever is there.
                known = true;
                if (request.Seen == unseen)
                {
                    if (request.IsGivenUp)
                    {
                        var isReadable = unseen.TryGetCurrent(out _);
                        Know(unreadable);
                        (replacing, keepsFallback, fallback) = (true, isReadable, beforeUnreadable);
                        return;
                    }

                    // It can be deleted now, but not saved over.
                    knownSince = heldSince;
                    basis = null;
                    removable = unreadable;
                }

                return;
            }

            // Several callers get the answer that holds the saves back. Once one of them has gone on from it, the
            // others' word for it is old. The game knows of something all the same.
            if (request.Seen != unseen)
            {
                known |= request.Seen.NothingStored || request.Seen.TryGetCurrent(out _);
                return;
            }

            if (unseen.TryGetCurrent(out var current))
            {
                Know(current.Revision);
            }
            else if (unseen.NothingStored)
            {
                Know(null);
            }
            else
            {
                // What is stored is not known, so the next save will be told again.
                unseen = null;
            }
        }

        private void Know(string revision)
        {
            known = true;
            knownSince = ++clock;
            basis = revision;
            removable = revision;
            (replacing, keepsFallback, fallback) = (false, false, null);
            unseen = null;
            unanswered.Clear();
        }

        // A save nobody answered did arrive, before or after the one that now runs into it.
        private bool IsOwn(Reading read)
        {
            if (read.Id == null || !unanswered.Remove(read.Id))
            {
                return false;
            }

            Follow(read);
            return true;
        }

        // Replacing what the game gave up failed or was cut off, which left the state before it. That was given up too.
        private bool IsFallback(Reading read)
        {
            if (fallback == null || read.Revision != fallback)
            {
                return false;
            }

            Follow(read);
            return true;
        }

        private void Follow(Reading read)
        {
            basis = read.Revision;
            removable = read.Revision;
            (replacing, keepsFallback, fallback) = (false, false, null);
        }

        /// <summary>Holds later saves back until the game has seen what is stored.</summary>
        private async Task<SaveAnswer<T>> HoldAsync(SaveStatus status, Reading read, string detail)
        {
            var before = IsKept(read.Status) ? await ReadAsync(true) : new Reading { Status = SaveStatus.Missing };
            if (before.Status != SaveStatus.Done && before.Status != SaveStatus.Missing && !IsKept(before.Status))
            {
                // It may be a good one, so nobody can give the save up yet. The next request looks again.
                return new SaveAnswer<T>(before.Status, detail: read.Detail + " " + ProblemBefore(before));
            }

            heldSince = ++clock;
            if (read.Status == SaveStatus.Done)
            {
                unseen = new SaveAnswer<T>(status, read.State, detail: detail);
            }
            else if (read.Status == SaveStatus.Missing)
            {
                unseen = new SaveAnswer<T>(status, nothingStored: true, detail: detail);
            }
            else if (IsKept(read.Status))
            {
                unreadable = read.Revision;
                beforeUnreadable = before.Revision;

                // A state before it that a later version can read is lost with it, so that is what the game is told.
                var isNewer = read.Status == SaveStatus.NewerVersion || before.Status == SaveStatus.NewerVersion;
                unseen = new SaveAnswer<T>(isNewer ? SaveStatus.NewerVersion : read.Status, isNewer ? null : before.State,
                    detail: IsKept(before.Status) ? read.Detail + " " + ProblemBefore(before) : read.Detail);
            }
            else
            {
                unseen = new SaveAnswer<T>(status, detail: detail ?? read.Detail);
            }

            return unseen;
        }

        private async Task<Reading> ReadAsync(bool older)
        {
            var answer = await BackendCall(() => backend.ReadAsync(type.Name, older), SaveStatus.Failed);
            var read = new Reading
            {
                Status = answer.Status, Bytes = answer.Bytes, Revision = answer.Revision, Detail = answer.Detail
            };
            if (answer.Status != SaveStatus.Done)
            {
                return read;
            }

            try
            {
                if (!SaveEnvelope.TryUnwrap(answer.Bytes, out var envelope, out var document))
                {
                    read.Status = SaveStatus.NewerVersion;
                    read.Detail = "Written by a later version of the package.";
                    return read;
                }

                read.Id = envelope.Id;
                if (envelope.Version > type.Version)
                {
                    read.Status = SaveStatus.NewerVersion;
                    read.Detail = $"Version {envelope.Version}, and this game reads up to {type.Version}.";
                    return read;
                }

                if (envelope.Format != format.Name)
                {
                    throw new FormatException($"Written as {envelope.Format}, not {format.Name}.");
                }

                var value = type.Read(format, document, envelope.Version);
                read.State = new Saved<T>(value, answer.Revision, envelope.SavedAtUtc);
            }
            catch (Exception problem)
            {
                read.Status = SaveStatus.Unreadable;
                read.Detail = problem.Message;
            }

            return read;
        }

        private async Task<BackendAnswer> BackendCall(Func<Task<BackendAnswer>> call, SaveStatus ifItThrows)
        {
            try
            {
                var task = call();
                if (inline && !task.IsCompleted)
                {
                    throw new InvalidOperationException("The backend says it is inline and isn't.");
                }

                return await task;
            }
            catch (Exception problem)
            {
                return new BackendAnswer(ifItThrows, detail: problem.Message);
            }
        }

        private static string ProblemBefore(Reading before)
        {
            return $"The state before it couldn't be read: {before.Status}. {before.Detail}";
        }

        private static bool IsKept(SaveStatus status)
        {
            return status == SaveStatus.Unreadable || status == SaveStatus.NewerVersion;
        }

        private struct Reading
        {
            internal SaveStatus Status;
            internal Saved<T> State;
            internal string Id;
            internal string Revision;
            internal byte[] Bytes;
            internal string Detail;
        }

        private sealed class Request
        {
            internal readonly Pending<SaveAnswer<T>> Answer = new();
            internal readonly Kind Kind;
            internal T Value;
            internal SaveAnswer<T> Seen;
            internal Saved<T> State;

            /// <summary>When a load's answer came, by the document's own clock.</summary>
            internal long Arrived;

            /// <summary>The load whose answer, in <see cref="Seen"/>, the game has.</summary>
            internal Request Load;

            /// <summary>The player gave up what <see cref="Seen"/> told of.</summary>
            internal bool IsGivenUp;

            internal Request(Kind kind)
            {
                Kind = kind;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Persistence
{
    /// <summary>
    /// Keeps each save in two files of a folder, <c>save.{name}.a</c> and <c>save.{name}.b</c>, and always writes over
    /// the older. A write cut off at any point leaves the other one whole, without counting on a file system to swap
    /// files in one step.
    /// <para>
    /// On Windows a second running copy of the game on the same folder is kept from writing in between. On macOS and
    /// Linux it isn't in a built player, where Unity's file locks hold within one process only.
    /// </para>
    /// </summary>
    public sealed class FileBackend : ISaveBackend, IReplacingBackend
    {
        private const string Start = "save.";
        private const string LockName = "lock";
        private static readonly string[] Ends = { ".a", ".b" };
        private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(1);

        private readonly string folder;
        private readonly object gate = new();
        private readonly Stopwatch waited = new();

        // For tests: a disk that is full, say.
        internal Action BeforeFinishing;

        public BackendTraits Traits => BackendTraits.Inline | BackendTraits.AnyThread;

        /// <param name="folder">
        /// The game's own, such as one in <c>Application.persistentDataPath</c>. Made when it is first needed.
        /// </param>
        public FileBackend(string folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                throw new ArgumentException("The saves need a folder.", nameof(folder));
            }

            this.folder = Path.GetFullPath(folder);
            RealStore.CheckFolder(this.folder);
        }

        public Task<BackendAnswer> ReadAsync(string name, bool older)
        {
            return Answer(() =>
            {
                var stored = Look(name);
                if (!older)
                {
                    return new BackendAnswer(stored.Status, stored.Current?.Content, stored.Current?.Revision, stored.Detail);
                }

                return stored.Older == null
                    ? new BackendAnswer(SaveStatus.Missing)
                    : new BackendAnswer(StatusOf(stored.Older), stored.Older.Content, stored.Older.Revision);
            });
        }

        public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
        {
            return Answer(() =>
            {
                var stored = Look(name);
                if (stored.Status != SaveStatus.Done && stored.Status != SaveStatus.Missing)
                {
                    return new BackendAnswer(stored.Status, detail: stored.Detail);
                }

                return stored.Current?.Revision == expected
                    ? Put(OtherPath(name, stored.Current), stored.Current, bytes)
                    : new BackendAnswer(SaveStatus.Conflict);
            });
        }

        Task<BackendAnswer> IReplacingBackend.ReplaceAsync(string name, byte[] bytes, string expected, bool keepsOlder)
        {
            return Answer(() =>
            {
                var stored = Look(name);
                if (stored.Current == null || stored.Current.Revision != expected)
                {
                    return new BackendAnswer(SaveStatus.Conflict);
                }

                if (stored.Current.State == FileCopyState.Whole)
                {
                    var path = keepsOlder ? stored.Current.Path : OtherPath(name, stored.Current);
                    return Put(path, stored.Current, bytes);
                }

                if (stored.Older?.State == FileCopyState.Whole)
                {
                    return Put(stored.Current.Path, stored.Older, bytes);
                }

                // A damaged file counts as the later one whatever its number, so it has to go, but not before the save is stored.
                var answer = Put(OtherPath(name, stored.Current), null, bytes);
                File.Delete(stored.Current.Path);
                return answer;
            });
        }

        private BackendAnswer Put(string path, FileCopy before, byte[] bytes)
        {
            var file = Open(path, FileMode.Create, FileAccess.Write, FileShare.None);
            try
            {
                var revision = FileCopy.Write(file, (before?.Number ?? 0) + 1, bytes, BeforeFinishing);
                file.Dispose();
                return new BackendAnswer(SaveStatus.Done, revision: revision);
            }
            catch
            {
                // What was here is gone already, and on a full disk the rest is only in the way.
                Clear(file, path);
                throw;
            }
        }

        private string OtherPath(string name, FileCopy copy)
        {
            return copy?.Path == PathOf(name, 0) ? PathOf(name, 1) : PathOf(name, 0);
        }

        public Task<BackendAnswer> DeleteAsync(string name, string expected)
        {
            return Answer(() =>
            {
                var stored = Look(name);
                if (stored.Status == SaveStatus.Missing)
                {
                    // A write cut off may have left something.
                    File.Delete(PathOf(name, 0));
                    File.Delete(PathOf(name, 1));
                    return new BackendAnswer(SaveStatus.Missing);
                }

                if (stored.Current.Revision != expected)
                {
                    return new BackendAnswer(SaveStatus.Conflict);
                }

                // The current one last: cut off in between, the older must not come back in its place.
                File.Delete(stored.Current.Path == PathOf(name, 0) ? PathOf(name, 1) : PathOf(name, 0));
                File.Delete(stored.Current.Path);
                return new BackendAnswer(SaveStatus.Done);
            });
        }

        public Task<SaveList> ListAsync(string prefix)
        {
            return Task.FromResult(Locked(() =>
            {
                var names = Directory.GetFiles(folder)
                    .Select(Path.GetFileName)
                    .Where(file => file.Length > Start.Length + 2 && file.StartsWith(Start, StringComparison.Ordinal)
                        && Ends.Any(end => file.EndsWith(end, StringComparison.Ordinal)))
                    .Select(file => file.Substring(Start.Length, file.Length - Start.Length - 2))
                    .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
                    .Distinct()
                    .Where(name => Look(name).Status != SaveStatus.Missing)
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToArray();
                return new SaveList(SaveStatus.Done, names);
            }, problem => new SaveList(SaveStatus.Failed, detail: problem)));
        }

        private Task<BackendAnswer> Answer(Func<BackendAnswer> work)
        {
            return Task.FromResult(Locked(work, problem => new BackendAnswer(SaveStatus.Failed, detail: problem)));
        }

        // Between looking and writing nobody else may write, another copy of the game included.
        private T Locked<T>(Func<T> work, Func<string, T> failed)
        {
            // Again, as it may have been made before the tests began.
            RealStore.CheckFolder(folder);
            lock (gate)
            {
                try
                {
                    waited.Restart();
                    Directory.CreateDirectory(folder);
                    using (Open(Path.Combine(folder, LockName), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
                    {
                        return work();
                    }
                }
                catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException)
                {
                    return failed(problem.Message);
                }
            }
        }

        // Waits for whoever has the file open, another copy of the game or a virus scanner, but not for ever.
        private FileStream Open(string path, FileMode mode, FileAccess access, FileShare share)
        {
            while (true)
            {
                try
                {
                    return new FileStream(path, mode, access, share);
                }
                catch (IOException problem) when (IsInUse(problem) && waited.Elapsed < LongestWait)
                {
                    Thread.Sleep(5);
                }
            }
        }

        private static void Clear(FileStream file, string path)
        {
            try
            {
                file.Dispose();
            }
            catch (IOException)
            {
                // It flushes what it still has, which fails for the same reason; the file is closed all the same.
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException)
            {
                // It stays, as a write cut off.
            }
        }

        private static bool IsInUse(IOException problem)
        {
            // Windows: a sharing or a lock violation.
            var code = problem.HResult & 0xffff;
            return code == 32 || code == 33;
        }

        private Stored Look(string name)
        {
            var copies = new[] { ReadCopy(PathOf(name, 0)), ReadCopy(PathOf(name, 1)) }
                .Where(copy => copy != null)
                .OrderByDescending(copy => copy.Number)
                .ToArray();
            var newer = copies.FirstOrDefault(copy => copy.State == FileCopyState.Newer);
            if (newer != null)
            {
                return new Stored(SaveStatus.NewerVersion, newer,
                    copies.FirstOrDefault(copy => copy != newer && copy.State != FileCopyState.Cut),
                    "Written by a later version of the package.");
            }

            // A copy cut off was never answered with Done, so it doesn't count. Both can't be, unless they were damaged.
            var counting = copies.Where(copy => copy.State != FileCopyState.Cut).ToArray();
            if (counting.Length == 0)
            {
                return copies.Length < 2
                    ? new Stored(SaveStatus.Missing, null, null, null)
                    : new Stored(SaveStatus.Unreadable, copies[0], null, "Both files are cut off.");
            }

            var older = counting.Skip(1).FirstOrDefault();
            return counting[0].State == FileCopyState.Whole
                ? new Stored(SaveStatus.Done, counting[0], older, null)
                : new Stored(SaveStatus.Unreadable, counting[0], older, "The file is damaged.");
        }

        private static SaveStatus StatusOf(FileCopy copy)
        {
            return copy.State == FileCopyState.Whole ? SaveStatus.Done
                : copy.State == FileCopyState.Newer ? SaveStatus.NewerVersion : SaveStatus.Unreadable;
        }

        private FileCopy ReadCopy(string path)
        {
            try
            {
                using var stream = Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var bytes = new byte[stream.Length];
                var read = 0;
                while (read < bytes.Length)
                {
                    var more = stream.Read(bytes, read, bytes.Length - read);
                    if (more == 0)
                    {
                        throw new EndOfStreamException();
                    }

                    read += more;
                }

                return FileCopy.Parse(path, bytes);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }

        private string PathOf(string name, int copy)
        {
            return Path.Combine(folder, Start + name + Ends[copy]);
        }

        private sealed class Stored
        {
            internal readonly SaveStatus Status;
            internal readonly FileCopy Current;
            internal readonly FileCopy Older;
            internal readonly string Detail;

            internal Stored(SaveStatus status, FileCopy current, FileCopy older, string detail)
            {
                Status = status;
                Current = current;
                Older = older;
                Detail = detail;
            }
        }
    }
}

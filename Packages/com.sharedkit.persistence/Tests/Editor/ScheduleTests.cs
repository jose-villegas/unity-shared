using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Shared.Persistence.Tests
{
    /// <summary>
    /// A server that answers late, a game whose code behind an await runs a frame later, and loads, cancelled loads,
    /// saves and deletes in any order in between. Whatever the order, nothing is replaced that the game hasn't seen.
    /// </summary>
    public sealed class ScheduleTests
    {
        private const int Schedules = 1500;
        private const int Steps = 40;

        [Test]
        public void ASaveBetweenALoadsAnswerAndTheGameReadingItReplacesNothing()
        {
            Frames.Play(frames =>
            {
                var server = new LateServer(new Random(1));
                server.WriteElsewhere(500);
                var document = new Saves(server).Open(LateServer.Type);
                var world = 0;
                var loading = Load();
                server.AnswerAll();
                while (!frames.IsIdle)
                {
                    // An autosave in every gap there is.
                    if (world == 0)
                    {
                        _ = document.SaveAsync(new SavesTests.Purse { Cash = 0 });
                    }

                    frames.RunOne();
                    server.AnswerAll();
                }

                Assert.IsTrue(loading.IsCompleted);
                Assert.AreEqual(500, world);
                Assert.AreEqual(500, server.Cash);

                async Task Load()
                {
                    world = SavesTests.Current(await document.LoadAsync());
                }
            });
        }

        [Test]
        public void ADeleteDuringALoadRemovesNothingUnseen()
        {
            Frames.Play(frames =>
            {
                var server = new LateServer(new Random(1));
                server.WriteElsewhere(1);
                var document = new Saves(server).Open(LateServer.Type);
                Finish(frames, server, document.LoadAsync());
                server.WriteElsewhere(2);
                var loading = document.LoadAsync();
                var deleting = document.DeleteAsync();
                Finish(frames, server, loading, deleting);
                Assert.AreEqual(SaveStatus.Conflict, deleting.Result.Status);
                Assert.AreEqual(2, server.Cash);
            });
        }

        [Test]
        public void OfTwoLoadsAnsweredBeforeTheGameReadsEitherTheLaterCounts()
        {
            Frames.Play(frames =>
            {
                var server = new LateServer(new Random(1)) { LosesAnswers = false };
                server.WriteElsewhere(1);
                var document = new Saves(server).Open(LateServer.Type);
                var first = document.LoadAsync();

                // The first is under way, so this is one of its own; it is sent once the first is answered.
                var second = document.LoadAsync();
                server.AnswerOne();
                server.WriteElsewhere(2);
                Finish(frames, server, first, second);
                Assert.AreEqual((1, 2), (SavesTests.Current(first.Result), SavesTests.Current(second.Result)));
                var saving = document.SaveAsync(new SavesTests.Purse { Cash = 3 });
                Finish(frames, server, saving);
                Assert.AreEqual(SaveStatus.Done, saving.Result.Status);
            });
        }

        [Test]
        public void NoScheduleReplacesADocumentUnseen()
        {
            for (var seed = 0; seed < Schedules; seed++)
            {
                Frames.Play(frames => new DocumentGame(seed, frames).Play());
            }
        }

        [Test]
        public void NoScheduleLosesASetting()
        {
            for (var seed = 0; seed < Schedules; seed++)
            {
                Frames.Play(frames => new SettingsGame(seed, frames).Play());
            }
        }

        private static void Finish(Frames frames, LateServer server, params Task[] tasks)
        {
            for (var i = 0; i < 1000 && !(frames.IsIdle && server.IsIdle); i++)
            {
                server.AnswerAll();
                frames.RunAll();
            }

            foreach (var task in tasks)
            {
                Assert.IsTrue(task.IsCompleted, "Nobody waits for ever");
                task.GetAwaiter().GetResult();
            }
        }

        /// <summary>Does something at random, over and over, in every gap between two pieces of work.</summary>
        private abstract class Game
        {
            protected readonly int Seed;
            protected readonly Random Random;
            protected readonly LateServer Server;
            protected readonly List<Task> Tasks = new();
            private readonly List<CancellationTokenSource> limits = new();
            private readonly Frames frames;

            protected Game(int seed, Frames frames)
            {
                Seed = seed;
                Random = new Random(seed);
                Server = new LateServer(Random);
                this.frames = frames;
            }

            protected abstract void Act();

            protected CancellationToken Limit()
            {
                limits.Add(new CancellationTokenSource());
                return limits[limits.Count - 1].Token;
            }

            protected void GiveUp()
            {
                if (limits.Count > 0)
                {
                    limits[Random.Next(limits.Count)].Cancel();
                }
            }

            protected void PlaySteps()
            {
                for (var step = 0; step < Steps; step++)
                {
                    switch (Random.Next(3))
                    {
                        case 0:
                            Act();
                            break;
                        case 1:
                            Server.AnswerOne();
                            break;
                        default:
                            if (!frames.IsIdle)
                            {
                                frames.RunOne();
                            }

                            break;
                    }
                }

                Finish();
            }

            protected void Finish()
            {
                ScheduleTests.Finish(frames, Server, Tasks.ToArray());
                Tasks.Clear();
            }
        }

        private sealed class DocumentGame : Game
        {
            private readonly ISaveDocument<SavesTests.Purse> document;

            // Every state has a number of its own, so what the game has seen is a set of numbers.
            private readonly HashSet<int> seen = new();
            private readonly HashSet<int> own = new();
            private readonly Dictionary<int, HashSet<int>> knownToSave = new();
            private HashSet<int> knownToDelete = new();
            private int last;

            internal DocumentGame(int seed, Frames frames) : base(seed, frames)
            {
                document = new Saves(Server).Open(LateServer.Type);
                Server.Replacing = (before, after) =>
                {
                    var known = after.HasValue ? knownToSave[after.Value] : knownToDelete;
                    Assert.IsTrue(own.Contains(before) || known.Contains(before),
                        $"Seed {Seed}: {before} was replaced by {after?.ToString() ?? "nothing"} unseen");
                };
            }

            internal void Play()
            {
                Server.WriteElsewhere(++last);
                if (Random.Next(2) == 0)
                {
                    Tasks.Add(LoadAsync(default));
                    Finish();
                }

                PlaySteps();
                Server.LosesAnswers = false;
                Tasks.Add(LoadAsync(default));
                Finish();
                var saving = SaveAsync();
                Tasks.Add(saving);
                Finish();
                Assert.AreEqual(last, Server.Cash, $"Seed {Seed}: after a load a save goes through");
            }

            protected override void Act()
            {
                switch (Random.Next(9))
                {
                    case 0:
                        Tasks.Add(LoadAsync(default));
                        break;
                    case 1:
                    case 2:
                        Tasks.Add(LoadAsync(Limit()));
                        break;
                    case 3:
                        GiveUp();
                        break;
                    case 4:
                        // Before anything was loaded a delete is meant for whatever is there.
                        if (seen.Count > 0)
                        {
                            Tasks.Add(DeleteAsync());
                        }

                        break;
                    case 5:
                        Server.WriteElsewhere(++last);
                        break;
                    default:
                        Tasks.Add(SaveAsync());
                        break;
                }
            }

            private async Task LoadAsync(CancellationToken ct)
            {
                try
                {
                    See(await document.LoadAsync(ct));
                }
                catch (OperationCanceledException)
                {
                }
            }

            private async Task SaveAsync()
            {
                var number = ++last;
                own.Add(number);
                knownToSave[number] = new HashSet<int>(seen);
                GoOnFrom(await document.SaveAsync(new SavesTests.Purse { Cash = number }));
            }

            private async Task DeleteAsync()
            {
                knownToDelete = new HashSet<int>(seen);
                GoOnFrom(await document.DeleteAsync());
            }

            private void GoOnFrom(SaveAnswer<SavesTests.Purse> answer)
            {
                if (answer.Status == SaveStatus.Conflict && Random.Next(2) == 0)
                {
                    See(answer);
                    document.Rebase(answer);
                }
            }

            private void See(SaveAnswer<SavesTests.Purse> answer)
            {
                if (answer.TryGetCurrent(out var state))
                {
                    seen.Add(state.Value.Cash);
                }
            }
        }

        private sealed class SettingsGame : Game
        {
            private const string Elsewhere = "elsewhere";

            private readonly ISaves saves;
            private readonly List<string> stored = new();
            private ISettingsDocument settings;
            private int last;

            internal SettingsGame(int seed, Frames frames) : base(seed, frames)
            {
                saves = new Saves(Server);
                Server.ReplacingSettings = (before, after) =>
                {
                    Assert.AreEqual(Number(before, Elsewhere), Number(after, Elsewhere),
                        $"Seed {Seed}: what another device chose was replaced unseen");
                    foreach (var key in stored)
                    {
                        Assert.AreEqual(1, Number(after, key), $"Seed {Seed}: {key} was stored, and is gone");
                    }
                };
            }

            internal void Play()
            {
                ChooseElsewhere();
                Server.IsOffline = Random.Next(2) == 0;
                Tasks.Add(OpenAsync());
                Finish();
                Server.IsOffline = false;
                PlaySteps();
                Server.LosesAnswers = false;
                Tasks.Add(ChooseAsync());
                Finish();
                foreach (var key in stored)
                {
                    Assert.AreEqual(1, Number(Server.Settings, key), $"Seed {Seed}: {key}");
                }

                Assert.Contains("choice" + last, stored, $"Seed {Seed}: the last choice goes through");
            }

            protected override void Act()
            {
                switch (Random.Next(8))
                {
                    case 0:
                        Tasks.Add(LoadAsync(default));
                        break;
                    case 1:
                    case 2:
                        Tasks.Add(LoadAsync(Limit()));
                        break;
                    case 3:
                        GiveUp();
                        break;
                    case 4:
                        ChooseElsewhere();
                        break;
                    case 5:
                        Tasks.Add(OpenAsync());
                        break;
                    default:
                        Tasks.Add(ChooseAsync());
                        break;
                }
            }

            private async Task OpenAsync()
            {
                settings = await Settings.OpenAsync(saves, LateServer.SettingsName);
            }

            private async Task LoadAsync(CancellationToken ct)
            {
                try
                {
                    await settings.LoadAsync(ct);
                }
                catch (OperationCanceledException)
                {
                }
            }

            // As the README has it, for as long as it takes.
            private async Task ChooseAsync()
            {
                var key = "choice" + ++last;
                var mine = settings;
                mine.SetInt(key, 1);
                var answer = await mine.SaveAsync();
                while (answer.Status == SaveStatus.Conflict)
                {
                    mine.Take(answer);
                    mine.SetInt(key, 1);
                    answer = await mine.SaveAsync();
                }

                if (answer.Status == SaveStatus.Done)
                {
                    stored.Add(key);
                }
            }

            private void ChooseElsewhere()
            {
                Server.ChooseElsewhere(Elsewhere, 1000 + Seed + Steps * ++last);
            }

            private static int Number(SettingsSave save, string key)
            {
                var entry = save.Entries.SingleOrDefault(one => one.Key == key);
                return entry == null ? 0 : int.Parse(entry.Text);
            }
        }

        /// <summary>Unity's way: what is posted runs on the same thread, later.</summary>
        private sealed class Frames : SynchronizationContext
        {
            private readonly Queue<(SendOrPostCallback Work, object State)> posted = new();

            internal bool IsIdle => posted.Count == 0;

            internal static void Play(Action<Frames> play)
            {
                var usual = Current;
                var frames = new Frames();
                SetSynchronizationContext(frames);
                try
                {
                    play(frames);
                }
                finally
                {
                    SetSynchronizationContext(usual);
                }
            }

            public override void Post(SendOrPostCallback work, object state)
            {
                posted.Enqueue((work, state));
            }

            public override SynchronizationContext CreateCopy()
            {
                return this;
            }

            internal void RunOne()
            {
                var (work, state) = posted.Dequeue();
                work(state);
            }

            internal void RunAll()
            {
                while (!IsIdle)
                {
                    RunOne();
                }
            }
        }

        /// <summary>Carries a request out some time after it was sent, and answers some time after that.</summary>
        private sealed class LateServer : ISaveBackend
        {
            internal const string SettingsName = "settings";
            internal static readonly SaveType<SavesTests.Purse> Type = new SaveType<SavesTests.Purse>("world", 1);
            private static readonly SaveType<SettingsSave> SettingsType = new SaveType<SettingsSave>(SettingsName, 1);

            private readonly MemoryBackend stored = new();
            private readonly Queue<Action> under = new();
            private readonly Random random;

            internal Action<int, int?> Replacing;
            internal Action<SettingsSave, SettingsSave> ReplacingSettings;
            internal bool IsOffline;
            internal bool LosesAnswers = true;

            public BackendTraits Traits => BackendTraits.None;

            internal bool IsIdle => under.Count == 0;

            internal int? Cash => Read(Type)?.Cash;

            internal SettingsSave Settings => Read(SettingsType) ?? new SettingsSave();

            internal LateServer(Random random)
            {
                this.random = random;
            }

            internal void WriteElsewhere(int cash)
            {
                Write(Type, new SavesTests.Purse { Cash = cash });
            }

            internal void ChooseElsewhere(string key, int value)
            {
                var whole = Settings;
                whole.Entries.RemoveAll(entry => entry.Key == key);
                whole.Entries.Add(new SettingsEntry { Key = key, Kind = "int", Text = value.ToString() });
                Write(SettingsType, whole);
            }

            internal void AnswerOne()
            {
                if (!IsIdle)
                {
                    under.Dequeue()();
                }
            }

            internal void AnswerAll()
            {
                while (!IsIdle)
                {
                    AnswerOne();
                }
            }

            public Task<BackendAnswer> ReadAsync(string name, bool older)
            {
                return Later(() => stored.ReadAsync(name, older).Result);
            }

            public Task<BackendAnswer> WriteAsync(string name, byte[] bytes, string expected)
            {
                return Later(() => Change(name, () => stored.WriteAsync(name, bytes, expected).Result));
            }

            public Task<BackendAnswer> DeleteAsync(string name, string expected)
            {
                return Later(() => Change(name, () => stored.DeleteAsync(name, expected).Result));
            }

            public Task<SaveList> ListAsync(string prefix)
            {
                return stored.ListAsync(prefix);
            }

            private BackendAnswer Change(string name, Func<BackendAnswer> change)
            {
                var cash = Cash;
                var settings = Settings;
                var answer = change();
                if (answer.Status == SaveStatus.Done && name == SettingsName)
                {
                    ReplacingSettings?.Invoke(settings, Settings);
                }
                else if (answer.Status == SaveStatus.Done && cash.HasValue)
                {
                    Replacing?.Invoke(cash.Value, Cash);
                }

                return LosesAnswers && random.Next(12) == 0 ? new BackendAnswer(SaveStatus.NoAnswer) : answer;
            }

            private Task<BackendAnswer> Later(Func<BackendAnswer> work)
            {
                if (IsOffline)
                {
                    return Task.FromResult(new BackendAnswer(SaveStatus.Offline));
                }

                var answer = new TaskCompletionSource<BackendAnswer>();
                under.Enqueue(() =>
                {
                    var done = work();
                    under.Enqueue(() => answer.SetResult(done));
                });
                return answer.Task;
            }

            private T Read<T>(SaveType<T> type) where T : class
            {
                return new Saves(stored).Open(type).LoadAsync().Result.TryGetCurrent(out var state) ? state.Value : null;
            }

            private void Write<T>(SaveType<T> type, T value) where T : class
            {
                var document = new Saves(stored).Open(type);
                _ = document.LoadAsync().Result;
                Assert.AreEqual(SaveStatus.Done, document.SaveAsync(value).Result.Status);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Shared.Persistence.Tests
{
    /// <summary>
    /// A server that answers late, a game whose code behind an await runs a frame later, and loads, cancelled loads,
    /// saves and deletes in any order in between, with requests that fail or are refused and saves the game can't read.
    /// Whatever the order, nothing is replaced that the game hasn't seen.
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

        // The load is given up, or its answer is there and the game hasn't come to read it.
        [Test]
        public void ADeleteRemovesNoSaveThatTheGameCannotReadAndWasNotToldOf([Values] bool newer, [Values] bool cancelled)
        {
            Frames.Play(frames =>
            {
                var server = new LateServer(new Random(1));
                server.WriteElsewhere(2);
                var document = new Saves(server).Open(LateServer.Type);
                Finish(frames, server, document.LoadAsync());
                server.WriteElsewhere(3, newer ? Kind.Newer : Kind.Damaged);
                using var limit = new CancellationTokenSource();
                var loading = document.LoadAsync(limit.Token);
                if (cancelled)
                {
                    limit.Cancel();
                }

                var deleting = document.DeleteAsync();
                Finish(frames, server, deleting);
                Assert.AreEqual(cancelled, loading.IsCanceled);
                var expected = newer ? SaveStatus.NewerVersion : SaveStatus.Unreadable;
                Assert.AreEqual(expected, deleting.Result.Status);
                Assert.AreEqual(3, server.Number);

                // Told of it now.
                deleting = document.DeleteAsync();
                Finish(frames, server, deleting);
                Assert.AreEqual(SaveStatus.Done, deleting.Result.Status);
                Assert.IsNull(server.Number);
            });
        }

        // The delete is refused, and what is there can't be looked at.
        [Test]
        public void WhatTheGameCannotReadIsNotSavedOverAfterARefusedDelete()
        {
            Frames.Play(frames =>
            {
                var server = new LateServer(new Random(1));
                server.WriteElsewhere(2, Kind.Newer);
                var document = new Saves(server).Open(LateServer.Type);
                Finish(frames, server, document.LoadAsync());
                server.Instead.Enqueue(SaveStatus.Refused);
                server.Instead.Enqueue(SaveStatus.Offline);
                var deleting = document.DeleteAsync();
                Finish(frames, server, deleting);
                Assert.AreEqual(SaveStatus.Refused, deleting.Result.Status);
                document.Rebase(deleting.Result);
                var saving = document.SaveAsync(new SavesTests.Purse { Cash = 3 });
                Finish(frames, server, saving);
                Assert.AreEqual(SaveStatus.NewerVersion, saving.Result.Status);
                Assert.AreEqual(2, server.Number);
            });
        }

        [Test]
        public void ASaveWhoseAnswerWasLostCanBeDeleted()
        {
            Frames.Play(frames =>
            {
                var server = new LateServer(new Random(1));
                var document = new Saves(server).Open(LateServer.Type);
                Finish(frames, server, document.LoadAsync());
                var saving = document.SaveAsync(new SavesTests.Purse { Cash = 3 });
                server.AnswerOne();
                server.LosesNext = true;
                Finish(frames, server, saving);
                Assert.AreEqual(SaveStatus.NoAnswer, saving.Result.Status);
                Assert.AreEqual(3, server.Number);
                var deleting = document.DeleteAsync();
                Finish(frames, server, deleting);
                Assert.AreEqual(SaveStatus.Done, deleting.Result.Status);
            });
        }

        [Test]
        public void AFirstDeleteThatFailsLeavesNothingKnown()
        {
            Frames.Play(frames =>
            {
                var server = new LateServer(new Random(1));
                server.WriteElsewhere(2);
                var document = new Saves(server).Open(LateServer.Type);
                var deleting = document.DeleteAsync();

                // It looks first what is there, and then the connection is gone.
                server.AnswerOne();
                server.IsOffline = true;
                Finish(frames, server, deleting);
                Assert.AreEqual(SaveStatus.Offline, deleting.Result.Status);
                server.IsOffline = false;
                server.WriteElsewhere(3);
                deleting = document.DeleteAsync();
                Finish(frames, server, deleting);
                Assert.AreEqual(SaveStatus.Done, deleting.Result.Status, "Meant for whatever is there");
            });
        }

        [Test]
        public void OfTwoLoadsAnsweredBeforeTheGameReadsEitherTheLaterCounts()
        {
            Frames.Play(frames =>
            {
                var server = new LateServer(new Random(1)) ;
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
                PlayDocument(seed);
            }
        }

        // Orders that only long runs came upon.
        [TestCase(702)]
        [TestCase(37438)]
        [TestCase(61313)]
        public void NoneOfTheRareOrdersLosesASetting(int seed)
        {
            PlaySettings(seed);
        }

        [Test]
        public void NoScheduleLosesASetting()
        {
            for (var seed = 0; seed < Schedules; seed++)
            {
                PlaySettings(seed);
            }
        }

        internal static void PlayDocument(int seed)
        {
            Frames.Play(frames => new DocumentGame(seed, frames).Play());
        }

        internal static void PlaySettings(int seed)
        {
            Frames.Play(frames => new SettingsGame(seed, frames).Play());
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

        private enum Kind
        {
            Usual,
            Newer,
            Damaged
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

            protected CancellationToken MaybeLimit()
            {
                return Random.Next(4) == 0 ? Limit() : default;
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
            private readonly List<(int Asked, HashSet<int> Known)> deletes = new();
            private bool knows;
            private int asked;
            private int last;

            internal DocumentGame(int seed, Frames frames) : base(seed, frames)
            {
                document = new Saves(Server).Open(LateServer.Type);
                Server.Replacing = (before, after) =>
                {
                    if (after.HasValue)
                    {
                        Assert.IsFalse(Server.IsForeign(before), $"Seed {Seed}: {before} can't be read, and was saved over");
                        Assert.IsTrue(own.Contains(before) || knownToSave[after.Value].Contains(before),
                            $"Seed {Seed}: {before} was replaced by {after} unseen");
                        return;
                    }

                    // One that was asked for while the game knew of nothing is meant for whatever is there.
                    if (Server.IsForeign(before) && Server.HasCopy)
                    {
                        return;
                    }

                    Assert.IsTrue(own.Contains(before) || deletes.Any(one => one.Known == null || one.Known.Contains(before)),
                        $"Seed {Seed}: {before} was deleted unseen");
                };
            }

            internal void Play()
            {
                ChangeElsewhere();
                if (Random.Next(2) == 0)
                {
                    Tasks.Add(LoadAsync(default));
                    Finish();
                }

                Server.HasTrouble = true;
                PlaySteps();
                Server.HasTrouble = false;
                Tasks.Add(LoadAsync(default));
                Finish();
                if (Server.IsForeign(Server.Number ?? 0))
                {
                    Tasks.Add(DeleteAsync(default));
                    Finish();
                    Assert.IsNull(Server.Number, $"Seed {Seed}: one the game was told of can be deleted");
                }

                Tasks.Add(SaveAsync(default));
                Finish();
                Assert.AreEqual(last, Server.Number, $"Seed {Seed}: after a load a save goes through");
            }

            protected override void Act()
            {
                switch (Random.Next(13))
                {
                    case 0:
                        Tasks.Add(LoadAsync(default));
                        break;
                    case 1:
                    case 2:
                        Tasks.Add(LoadAsync(Limit()));
                        break;
                    case 3:
                    case 4:
                        GiveUp();
                        break;
                    case 12:
                        Tasks.Add(SetAsideAsync(MaybeLimit()));
                        break;
                    case 5:
                    case 6:
                        Tasks.Add(DeleteAsync(MaybeLimit()));
                        break;
                    case 7:
                    case 8:
                        ChangeElsewhere();
                        break;
                    default:
                        Tasks.Add(SaveAsync(MaybeLimit()));
                        break;
                }
            }

            private void ChangeElsewhere()
            {
                var kind = Random.Next(6);
                Server.WriteElsewhere(++last, kind == 0 ? Kind.Newer : kind == 1 ? Kind.Damaged : Kind.Usual);
            }

            private async Task LoadAsync(CancellationToken ct)
            {
                try
                {
                    var order = ++asked;
                    var answer = await document.LoadAsync(ct);
                    Forget(order);
                    See(answer);
                }
                catch (OperationCanceledException)
                {
                }
            }

            private async Task SaveAsync(CancellationToken ct)
            {
                try
                {
                    var order = ++asked;
                    var number = ++last;
                    own.Add(number);
                    knownToSave[number] = new HashSet<int>(seen);
                    var answer = await document.SaveAsync(new SavesTests.Purse { Cash = number }, ct);
                    Forget(order);
                    if (answer.Status == SaveStatus.Done)
                    {
                        Assert.IsTrue(Server.Written.Any(one => one >= number), $"Seed {Seed}: {number} was never stored");
                        knows = true;
                    }

                    GoOnFrom(answer);
                }
                catch (OperationCanceledException)
                {
                }
            }

            private async Task DeleteAsync(CancellationToken ct)
            {
                try
                {
                    var order = ++asked;
                    deletes.Add((order, knows ? new HashSet<int>(seen) : null));
                    var answer = await document.DeleteAsync(ct);
                    Forget(order);
                    knows |= answer.Status == SaveStatus.Done || answer.Status == SaveStatus.Missing;
                    GoOnFrom(answer);
                }
                catch (OperationCanceledException)
                {
                }
            }

            private async Task SetAsideAsync(CancellationToken ct)
            {
                try
                {
                    var order = ++asked;
                    var answer = await document.SetAsideAsync(ct);
                    Forget(order);
                    knows |= answer.Status == SaveStatus.Done || answer.Status == SaveStatus.Missing;
                    GoOnFrom(answer);
                }
                catch (OperationCanceledException)
                {
                }
            }

            // They are carried out in order, so whatever was asked for before one that is answered is over.
            private void Forget(int order)
            {
                deletes.RemoveAll(one => one.Asked <= order);
            }

            private void GoOnFrom(SaveAnswer<SavesTests.Purse> answer)
            {
                if (LateServer.TryForeign(answer.Status, answer.Detail, out _))
                {
                    See(answer);
                }
                else if ((answer.Status == SaveStatus.Conflict || answer.Status == SaveStatus.Refused) && Random.Next(2) == 0)
                {
                    See(answer);
                    document.Rebase(answer);
                }
            }

            private void See(SaveAnswer<SavesTests.Purse> answer)
            {
                // The state before an unreadable one is nothing the next save may follow.
                if (LateServer.TryForeign(answer.Status, answer.Detail, out var number))
                {
                    seen.Add(number);
                    knows = true;
                }
                else if (answer.TryGetCurrent(out var state))
                {
                    seen.Add(state.Value.Cash);
                    knows = true;
                }
                else
                {
                    knows |= answer.NothingStored;
                }
            }
        }

        private sealed class SettingsGame : Game
        {
            private const string Elsewhere = "elsewhere";

            private readonly ISaves saves;
            private readonly HashSet<string> written = new();

            // What the game gave up knowingly, by keeping its own values.
            private readonly HashSet<string> givenUp = new();
            private ISettingsDocument settings;
            private int last;

            internal SettingsGame(int seed, Frames frames) : base(seed, frames)
            {
                saves = new Saves(Server);
                Server.ReplacingSettings = (before, after) =>
                {
                    var now = after == null ? new HashSet<string>() : Entries(after);
                    written.UnionWith(now);
                    if (before != null)
                    {
                        var lost = Entries(before).Where(entry => !now.Contains(entry) && !givenUp.Contains(entry)).ToList();
                        Assert.IsEmpty(lost, $"Seed {Seed}: replaced unseen");
                    }
                    else if (Server.HasForeignSettings)
                    {
                        Assert.IsNull(after, $"Seed {Seed}: settings that can't be read were saved over");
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
                Server.HasTrouble = true;
                PlaySteps();
                Server.HasTrouble = false;
                Tasks.Add(ChooseAsync(default));
                Finish();
                Assert.IsTrue(Entries(Server.Settings).Contains($"choice{last}=1"), $"Seed {Seed}: the last choice goes through");
            }

            protected override void Act()
            {
                switch (Random.Next(12))
                {
                    case 0:
                        Tasks.Add(LoadAsync(default));
                        break;
                    case 1:
                    case 2:
                        Tasks.Add(LoadAsync(Limit()));
                        break;
                    case 3:
                    case 4:
                        GiveUp();
                        break;
                    case 5:
                    case 6:
                        ChooseElsewhere();
                        break;
                    case 7:
                        Tasks.Add(OpenAsync());
                        break;
                    default:
                        Tasks.Add(ChooseAsync(MaybeLimit()));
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
            private async Task ChooseAsync(CancellationToken ct)
            {
                var key = "choice" + ++last;
                try
                {
                    for (var attempt = 0; attempt < 50; attempt++)
                    {
                        settings.SetInt(key, 1);
                        var answer = await settings.SaveAsync(ct);
                        if (answer.Status == SaveStatus.Done)
                        {
                            Assert.IsTrue(written.Contains(key + "=1"), $"Seed {Seed}: {key} is said to be stored");
                            return;
                        }

                        if (LateServer.TryForeign(answer.Status, answer.Detail, out _))
                        {
                            await settings.SetAsideAsync(ct);
                        }
                        else if (answer.Status != SaveStatus.Conflict && answer.Status != SaveStatus.Refused)
                        {
                            return;
                        }
                        else if (Random.Next(4) == 0 && settings.Keep(answer))
                        {
                            if (answer.TryGetCurrent(out var state))
                            {
                                givenUp.UnionWith(Entries(state.Value));
                            }
                        }
                        else
                        {
                            settings.Take(answer);
                        }
                    }

                    Assert.Fail($"Seed {Seed}: {key} never gets through");
                }
                catch (OperationCanceledException)
                {
                }
            }

            private void ChooseElsewhere()
            {
                var kind = Random.Next(8);
                Server.ChooseElsewhere(Elsewhere, ++last, kind == 0 ? Kind.Newer : kind == 1 ? Kind.Damaged : Kind.Usual);
            }

            private static HashSet<string> Entries(SettingsSave save)
            {
                return new HashSet<string>(save.Entries.Select(entry => entry.Key + "=" + entry.Text));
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

            private static readonly Regex Foreign = new(@"Version (\d+)|Written as x(\d+)");
            private static readonly JsonSaveFormat Json = new();

            private readonly MemoryBackend stored = new();
            private readonly Queue<Action> under = new();
            private readonly HashSet<int> foreign = new();
            private readonly Random random;

            /// <summary>What the next requests are answered with, none of them carried out.</summary>
            internal readonly Queue<SaveStatus> Instead = new();
            internal readonly List<int> Written = new();
            internal Action<int, int?> Replacing;
            internal Action<SettingsSave, SettingsSave> ReplacingSettings;
            internal bool IsOffline;
            internal bool HasTrouble;
            internal bool LosesNext;

            /// <summary>Whether what is being removed was kept under another name before.</summary>
            internal bool HasCopy { get; private set; }

            public BackendTraits Traits => BackendTraits.None;

            internal bool IsIdle => under.Count == 0;

            /// <summary>Of the state that is stored, whether the game can read it or not.</summary>
            internal int? Number => Read<SavesTests.Purse>("world", out var purse, out var number) ? purse?.Cash ?? number : null;

            internal int? Cash => Number;

            /// <summary>Null if there are none, or none that can be read.</summary>
            internal SettingsSave Settings => Read<SettingsSave>(SettingsName, out var save, out _) ? save : null;

            internal bool HasForeignSettings => Read<SettingsSave>(SettingsName, out var save, out _) && save == null;

            internal LateServer(Random random)
            {
                this.random = random;
            }

            internal bool IsForeign(int number)
            {
                return foreign.Contains(number);
            }

            /// <summary>Whether an answer tells of a state the game can't read, and of which.</summary>
            internal static bool TryForeign(SaveStatus status, string detail, out int number)
            {
                number = 0;
                if (status != SaveStatus.NewerVersion && status != SaveStatus.Unreadable)
                {
                    return false;
                }

                var match = Foreign.Match(detail);
                number = int.Parse(match.Groups[match.Groups[1].Success ? 1 : 2].Value);
                return true;
            }

            internal void WriteElsewhere(int number, Kind kind = Kind.Usual)
            {
                Write("world", new SavesTests.Purse { Cash = number }, number, kind);
            }

            internal void ChooseElsewhere(string key, int number, Kind kind)
            {
                var whole = Settings ?? new SettingsSave();
                whole.Entries.RemoveAll(entry => entry.Key == key);
                whole.Entries.Add(new SettingsEntry { Key = key, Kind = "int", Text = number.ToString() });
                Write(SettingsName, whole, number, kind);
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
                return Later(() => Fails(8) ? new BackendAnswer(Any(SaveStatus.Offline, SaveStatus.Failed, SaveStatus.NoAnswer))
                    : stored.ReadAsync(name, older).Result);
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
                if (Fails(8))
                {
                    return new BackendAnswer(Any(SaveStatus.Offline, SaveStatus.Refused, SaveStatus.NoAnswer, SaveStatus.Failed));
                }

                var number = Number;
                var settings = Settings;
                var before = stored.ReadAsync(name, false).Result;
                HasCopy = before.Status == SaveStatus.Done && stored.ListAsync(name + OpenDocument.Kept).Result.Names.Any(kept =>
                    stored.ReadAsync(kept, false).Result.Bytes.SequenceEqual(before.Bytes));
                var answer = change();
                if (answer.Status == SaveStatus.Done && name == SettingsName)
                {
                    if (settings == null && before.Status == SaveStatus.Done)
                    {
                        Assert.IsTrue(HasCopy, "Gone without a copy");
                        Assert.IsNull(Settings, "Settings that can't be read were saved over");
                    }

                    ReplacingSettings?.Invoke(settings, Settings);
                }
                else if (answer.Status == SaveStatus.Done && name == Type.Name)
                {
                    if (number.HasValue)
                    {
                        Replacing?.Invoke(number.Value, Number);
                    }

                    if (Number.HasValue)
                    {
                        Written.Add(Number.Value);
                    }
                }

                return Fails(12) ? new BackendAnswer(Any(SaveStatus.NoAnswer, SaveStatus.Failed)) : answer;
            }

            private bool Fails(int oneIn)
            {
                return HasTrouble && random.Next(oneIn) == 0;
            }

            private SaveStatus Any(params SaveStatus[] statuses)
            {
                return statuses[random.Next(statuses.Length)];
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
                    var done = Instead.Count > 0 ? new BackendAnswer(Instead.Dequeue()) : work();
                    under.Enqueue(() =>
                    {
                        answer.SetResult(LosesNext ? new BackendAnswer(SaveStatus.NoAnswer) : done);
                        LosesNext = false;
                    });
                });
                return answer.Task;
            }

            // False if nothing is stored. Without a value it is one the game can't read.
            private bool Read<T>(string name, out T value, out int number) where T : class
            {
                value = null;
                number = 0;
                var read = stored.ReadAsync(name, false).Result;
                if (read.Status != SaveStatus.Done)
                {
                    return false;
                }

                SaveEnvelope.TryUnwrap(read.Bytes, out var envelope, out var document);
                if (envelope.Format != Json.Name)
                {
                    number = int.Parse(envelope.Format.Substring(1));
                }
                else if (envelope.Version > 1)
                {
                    number = envelope.Version;
                }
                else
                {
                    value = Json.Read<T>(document);
                }

                return true;
            }

            private void Write<T>(string name, T value, int number, Kind kind) where T : class
            {
                // As a version the number has to be above the one the game reads.
                kind = number < 2 ? Kind.Usual : kind;
                var envelope = new SaveEnvelope(kind == Kind.Damaged ? "x" + number : Json.Name, kind == Kind.Newer ? number : 1,
                    Guid.NewGuid().ToString("N"), DateTime.UtcNow);
                if (kind != Kind.Usual)
                {
                    foreign.Add(number);
                }

                var before = stored.ReadAsync(name, false).Result;
                Assert.AreEqual(SaveStatus.Done,
                    stored.WriteAsync(name, envelope.Wrap(Json.Write(value)), before.Revision).Result.Status);
            }
        }
    }
}

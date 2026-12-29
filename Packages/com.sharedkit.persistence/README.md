# Persistence

Saves whole typed documents through one small backend that can be exchanged. **The package has no policy: it reports
what happened, and the game decides what to do about it.**

- **Documents.** A `SaveType` names a document, its class and its version. `Saves` opens it over a backend; it is loaded,
  saved and deleted whole.
- **Every call can wait, and can be answered with no.** It returns a `Task` with a `SaveStatus`, over memory just as over
  a server. Only cancelling and misuse throw. Nothing is sent again on its own, except a save that ran into the
  game's own earlier one.
- **Nobody is overwritten unseen.** A save is stored only if what is stored is still what the game last loaded, saved or
  was told of. Otherwise the answer is `Conflict`, or `Refused` if the backend doesn't accept it, and brings what is
  stored. Until the game has said that it saw this (`Rebase`, or a load), every later save gets the same answer, so an
  autosave can't undo it.
- **`TryGetCurrent`** gives the state an answer brought. Without one, `NothingStored` says whether that is because there
  is none; otherwise it isn't known, and no reason to begin a new game.
- **`Offline`** was never sent. **`NoAnswer`** may have arrived: a load tells, and the next save recognises it as the
  game's own.
- **`Unreadable` and `NewerVersion`** stay as they are and aren't saved over, unless the player gives one up: after
  `GiveUp` with the answer that told of it, the next save replaces exactly that one in one step. If that save fails or is
  cut off, a state before it that can be read is still there. A save counts as `NewerVersion` too if it is damaged and the
  state before it is of a newer one, and as `Failed` while that state can't be looked at. Over a backend of your own that
  itself refuses to write over damage, `GiveUp` can't replace anything: delete instead. `SetAsideAsync` moves one to a name of its
  own, which the answer's `Detail` gives, and the state before it to the same name with `-older` behind it. It moves
  nothing unless both are kept. `ListAsync("fleet.kept-")` finds them again.
- **Versions.** Raise a document's version whenever losing a new field would matter. An older build reads a save of the
  same version, leaves out the fields it doesn't know and stores the rest, without a `Conflict`. Every raise needs its
  step, or older saves are `Unreadable`; for a field that is only new it is
  `.Upgrade<FleetSave, FleetSave>(from: 1, old => old)`.
- **One backend and one `Saves` for each player.** After another one signed in, make both anew and open the documents
  again: what the old ones know belongs to the account before.
- **Loads.** What a load brings counts as seen when the game's code behind the `await` runs, not when it arrives. A save or
  a delete asked for before that goes by what the game knew until then, and gets `Conflict` if something else is stored.
  A cancelled load changes nothing. Behind `Task.WhenAll` the code runs later than the load counts as seen: await a load
  itself, or ask for no save until its answer was read.
- **Deletes.** Before the game has loaded or saved anything, `DeleteAsync` removes whatever is there. After that it removes
  only what the game knows, and an unreadable or newer save only once the game was told of it.
- **Order.** Requests to a document run one after another. While one save is under way only the newest of the later ones
  waits, and answers for those it replaced.
- **When the app goes away**, save and call `FlushAsync`. Over a backend on the device both are finished when it returns.
  Over a server they are only sent, if that: the next load tells. A save of `Settings` asked for while they are being
  loaded or set aside waits for that, and `FlushAsync` doesn't know of it.
- **Threads.** Call it from the main thread. A backend on the device that allows it writes ordinary saves on another, so
  hand over a document the game no longer changes. The type's `Check` and the format run there too: nothing of Unity's
  in them but `JsonUtility`.
- **While a screen is shown,** `LoadOnWorkerAsync` and `ListOnWorkerAsync` read such a backend on another thread too, and
  the code behind the await is back on the main one. The type's upgrades then run on that thread as well. `LoadAsync` and
  `ListAsync` have finished when they return, which a save on the way out may need.
- **The web** has no threads and the package waits without them, but nothing of it has been tried in a web player yet.

## Settings

`Settings` are values under keys, `int`, `float` and `string`, kept as one document of whichever `ISaves` the game hands
over. They are loaded once and then read without waiting:

```csharp
public async Task OpenSettingsAsync(ISaves saves, CancellationToken ct)
{
    var opening = Settings.OpenAsync(saves, "settings", new PlayerPrefsKeys(), ct);
    view.ShowWaiting(!opening.IsCompleted);     // over a backend on the device they are there at once
    settings = await opening;                   // an ISettingsDocument
    view.ShowWaiting(false);
    view.SetTextSize(settings.GetInt("TextSize", 100));
}

public async Task SetTextSizeAsync(int percent)
{
    settings.SetInt("TextSize", percent);
    view.SetTextSize(percent);
    var answer = await settings.SaveAsync();
    if (answer.Status == SaveStatus.Conflict)
    {
        settings.Take(answer);                  // everything as stored, so the other settings may look different now
        settings.SetInt("TextSize", percent);   // and once more what the player just chose
        answer = await settings.SaveAsync();
    }

    view.ShowSaved(answer.Status);
}
```

- **Three interfaces.** `ISettingsReader` reads, `ISettings` also sets and saves, and `ISettingsDocument` is for the one
  place that opens them and decides after a `Conflict`. All three can be mocked, and none says where the settings are kept.
- **`Opened`** is the answer to the last load that brought them, or to the last one as long as none did. Unless it is
  `Done` or `Missing` the settings aren't known, and each gives its older value, or else its fallback; whether to play on
  like that is up to the game. To ask again, call `LoadAsync` on them. `OpenAsync` over the same `ISaves` does that too
  and gives back the same object, never a second one. Either way, what was set and not saved is gone once the load has
  brought them.
- **`Take` or `Keep` after a `Conflict`.** `Take` goes on with what is stored; set again what the player just chose. `Keep`
  goes on with the values here and replaces the whole document, so a setting changed elsewhere is lost. It refuses, with
  `false`, if what is stored was never seen: after a start without an answer the game knows only what was set since, and
  every other choice of the player would be gone.
- **A slider** sets its value at every step and saves once, when it is let go.
- **Earlier builds.** A key that the document doesn't have is looked up in the reader given to `OpenAsync`. With
  `PlayerPrefsKeys` that is the same key in PlayerPrefs, of the same kind. It is never written or deleted there, so the
  earlier build still finds its own. `Delete` holds for both. It is looked up there each time, so keep a text that is
  needed every frame.
- **Other packages** that ask for a store of their own, for a language or a volume, get a few lines over `ISettings`.

## Files

`FileBackend` keeps each save in two files and writes over the older one. The first line of a file is written once the
rest is on the disk, so a write cut off by a crash or an empty battery is known as such and leaves the save before it. A
hash tells damage from a whole save.

- **Two running copies of a game on one folder:** on Windows they can't write at once, and the one that comes late is told
  `Conflict`. A call waits up to a second for the other copy, or for a virus scanner, and then answers `Failed`. In
  players for macOS and Linux Unity's file locks hold only within one process: there two copies can lose each other's
  saves, and the game has to see to it that only one runs.
- **`Done` means that the system took the save for the disk.** Unity doesn't pass on an error the disk reports only then;
  after one, a power cut may leave the save before.
- **On the web**, set `autoSyncPersistentDataPath` in the page's template, or the browser forgets the files.

## PlayerPrefs

`PlayerPrefsBackend` keeps small saves, such as settings, as one text each under a prefix of the game's. A text of more
than 2048 characters, about 1400 bytes of save, is answered with `Failed`: that is what Unity advises for a value, and the
constructor takes another limit. That is enough for about 20 settings; for more, raise it or take files. A damaged save
that is set aside may be longer. There is no older state to fall back on, and Unity doesn't say whether the device took
the value, so for a game's progress take files.

**Two running copies of a game** can overwrite each other's PlayerPrefs unseen, on every system: each reads them once at
its start and Unity has no lock for them. The `Conflict` between two copies is only told by files.

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.Persistence` | the interface, `Saves` and the backends |
| `Shared.Persistence.Testing` | for a game's tests: `FakeBackend`, and `SaveBackendContract`, the tests every backend has to pass. Only compiled where the package is listed under `testables` |
| `Shared.Persistence.TestGuard` | keeps tests away from the real saves, in every project with the Test Framework 1.4.0 or later |
| `Shared.Persistence.Tests`, `.PlayTests` | EditMode tests, and in Play Mode those for the guard and for a load over several frames |

## Wiring it in a game

```csharp
public static class GameSaves
{
    // Version 1 is still read. The check runs after reading and before writing.
    public static readonly SaveType<FleetSave> Fleet = new SaveType<FleetSave>("fleet", version: 2)
        .Upgrade<FleetSaveV1, FleetSave>(from: 1, old => old.ToVersion2())
        .Check(save => save.Cash < 0 ? "Negative cash" : null);

    // The one line that knows where saves are kept.
    public static ISaves Make() => new Saves(new FileBackend(Path.Combine(Application.persistentDataPath, "saves")));
}
```

`MemoryBackend` in its place forgets everything with the game. The document is a `[Serializable]` class for
`JsonUtility`; give `Saves` another `ISaveFormat` for anything else.

**Doubles:** `JsonUtility` changes the last digits of some. Where a value must come back exactly, such as a clock that a
simulation goes on from, keep it as a `long` with `BitConverter.DoubleToInt64Bits` and read it with `Int64BitsToDouble`.

In a test of the game, `GameSaves.Fleet.RequireStepsFrom(1)` throws if the way up from an old version has a gap.

Loading:

```csharp
public async Task OpenAsync(CancellationToken ct)
{
    view.ShowWaiting(true);
    var answer = await fleet.LoadAsync(ct);
    view.ShowWaiting(false);
    if (answer.Status == SaveStatus.Done && answer.TryGetCurrent(out var saved))
    {
        world.Apply(saved.Value);
    }
    else if (answer.Status == SaveStatus.Missing)
    {
        var kept = await saves.ListAsync("fleet.kept-", ct);
        if (kept.Status != SaveStatus.Done)
        {
            view.ShowProblem(kept.Status);
        }
        else if (kept.Names.Count > 0)
        {
            view.OfferKept(kept.Names);     // the game's choice: load one, or begin anew all the same
        }
        else
        {
            world.Apply(FleetSave.New());
        }
    }
    else
    {
        view.ShowProblem(answer.Status);    // the game's choice: ask again, sign in, update, set aside
    }
}
```

The look at the kept saves is for an app that was gone between setting a save aside and saving again: the document is
missing then, but the player's last good state is still there under a kept name.

Act first, and take it back if the answer is no:

```csharp
public async Task BuyNowAsync(string design)
{
    world.Buy(design);
    await SaveAsync();
}

public async Task SaveAsync()
{
    if (confirming)
    {
        return;                             // this save would leave out the purchase that is being confirmed
    }

    Follow(await fleet.SaveAsync(world.Snapshot()));
}

private void Follow(SaveAnswer<FleetSave> answer)
{
    if (answer.Status == SaveStatus.Refused || answer.Status == SaveStatus.Conflict)
    {
        // This game takes what is stored. It could as well ask the player, and save its own again after the Rebase.
        fleet.Rebase(answer);
        if (answer.TryGetCurrent(out var stored))
        {
            world.Apply(stored.Value);
        }
    }

    view.ShowSaved(answer.Status);
}
```

Wait until it is confirmed, then act:

```csharp
public async Task BuyConfirmedAsync(string design)
{
    if (confirming)
    {
        return;
    }

    confirming = true;
    view.ShowWaiting(true);
    var answer = await fleet.SaveAsync(world.SnapshotWith(design));
    if (answer.Status == SaveStatus.NoAnswer)
    {
        answer = await fleet.LoadAsync();   // did it arrive? What is stored says so
        if (answer.Status == SaveStatus.Done && answer.TryGetCurrent(out var stored))
        {
            world.Apply(stored.Value);
        }
    }
    else if (answer.Status == SaveStatus.Done)
    {
        world.Buy(design);
    }

    confirming = false;
    view.ShowWaiting(false);
    Follow(answer);
}
```

If that load gets no answer either, the purchase is still open: keep the button waiting, or go on without it and let the
next answer tell. Either is the game's choice.

The app going away:

```csharp
public void OnPause()
{
    // Nothing behind an await is sure to run any more, so this looks at the answer at once and tries a second time.
    for (var attempt = 0; attempt < 2; attempt++)
    {
        var saving = confirming ? null : fleet.SaveAsync(world.Snapshot());
        _ = saves.FlushAsync();
        if (saving == null || !saving.IsCompleted || saving.Result.Status != SaveStatus.Failed)
        {
            return;
        }
    }
}
```

Over a backend on the device the answer is there after the flush. Over a server it isn't: the next start's load tells.

A test against a server that says no:

```csharp
[Test]
public async Task ARefusedPurchaseIsTakenBack()
{
    var server = new FakeBackend();
    var world = new FakeWorld { Cash = 100 };
    var game = new Game(new Saves(server), world, new FakeView());
    await game.SaveAsync();

    server.RefuseNext();
    server.HoldNext();
    var buying = game.BuyNowAsync("hauler");
    Assert.IsFalse(buying.IsCompleted);
    server.Release();
    await buying;
    Assert.AreEqual(100, world.Cash);
}
```

## Tests never touch the real saves

PlayerPrefs and `Application.persistentDataPath` belong to whoever sits at the machine, and every editor of a project
shares them. While Unity runs tests, both are refused: `FileBackend` in that folder, `PlayerPrefsBackend` and
`PlayerPrefsKeys` throw and log an error, so the test fails. Nothing has to be switched on. Give a test a `MemoryBackend`,
a `FakeBackend` or a folder of its own. In Play Mode they are refused before the game's own start, its
`RuntimeInitializeOnLoadMethod` code too.

What runs before the tests in Edit Mode isn't guarded: `IPrebuildSetup`, `TestCaseSource` and static constructors of tests.

Code of the game's own that touches PlayerPrefs or that folder joins in with `RealStore.Check("PlayerPrefs")` or
`RealStore.CheckFolder(folder)` before it does. Tests run in a player are not guarded: that player has its own saves.

## A backend of your own

Implement the five members of `ISaveBackend` and derive a fixture from `SaveBackendContract`:

```csharp
public sealed class MyServerTests : SaveBackendContract
{
    protected override ISaveBackend MakeEmpty() => new MyServer(new EmptyTestAccount());

    protected override ISaveBackend Reopen(ISaveBackend backend) => new MyServer(((MyServer)backend).Account);

    // Revisions must differ between accounts. Without this the test for it is skipped.
    protected override ISaveBackend MakeOtherAccount(ISaveBackend backend) => new MyServer(new EmptyTestAccount());
}
```

This stores documents. Where a server decides over single actions, a purchase or a sale, that is an interface of the
game's own; the state it answers with goes into `Rebase(new Saved<FleetSave>(value, revision))`.

## Managed code stripping

`JsonUtility` finds a document's fields and constructor at run time, where the linker doesn't see the use. Keep the
document's classes, each class inside them and each old version, in a `link.xml` of the game:

```xml
<linker>
  <assembly fullname="MyGame">
    <type fullname="MyGame.FleetSave" preserve="all" />
    <type fullname="MyGame.FleetSaveV1" preserve="all" />
  </assembly>
</linker>
```

Check it once in a player built with the game's stripping level: save a document with every field set, load it, compare.

## Unity versions

Tested on 6000.6.3f1 only. `package.json` lets 6000.0 and later take it, but no earlier version has been tried.

# Leaderboards

World and country leaderboards over Google Play Games Services.

- **Targets.** A score goes to the world's board and, when the player's country has a board of its own, to the
  country's too (`LeaderboardTargets`). The country is read once a launch from the SIM, else the mobile network,
  else the locale's region (`DeviceCountry`).
- **Live and test boards.** The game says which board a build sends to: the test one wherever its dev tools can
  inflate a score. A build on the test board sends everything there, its country scores too (`LeaderboardBoards`).
  The package reads no build defines of its own.
- **Ids** come from an `ILeaderboardSettings`; `LeaderboardSettings` is a ScriptableObject for it
  (Create > Shared > Leaderboard Settings). A board without an id leaves the build without that board.
- **Sending.** `LeaderboardSubmitter.Submit(value)` keeps the best value not yet sent for each board
  (`IUnsentScoreStore`; `PlayerPrefsUnsentScoreStore` under the game's key) and sends it; one that can't be sent
  goes again once the player is signed in, at this launch or a later one, and whenever the game calls
  `SendKept()` (at the start of each run, say, for a score kept while the player was signed in but offline). The
  service keeps each player's best, so sending every run costs nothing.
- **Reading.** `ILeaderboardService.LoadAsync(target, span, count)` gives the top rows over today, the week or all
  time, with the player's own row wherever they stand. A page that can't be read says why
  (`LeaderboardStatus`) rather than throwing.
- **Logging** goes through `LeaderboardLog.Info` and `.Warn`, which the game may point at its own logger; by default
  they go to the Unity console.
- **The value** is the one whole number the board ranks, higher better. A game that ranks by more than one thing
  (a level, then a time) packs them into it itself.

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.Leaderboards` | everything above, and `NoLeaderboardService`, the stand-in where there is no leaderboard |
| `Shared.Leaderboards.PlayGames` | `PlayGamesLeaderboardService` and `PlayGamesLeaderboards.CreateOr`; needs the Play Games plugin's `Google.Play.Games` assembly |
| `Shared.Leaderboards.Tests` | EditMode tests |

## Wiring it in a game

```csharp
var board = devBuild ? LeaderboardBoard.Test : LeaderboardBoard.Live;
var targets = LeaderboardTargets.For(settings, board, DeviceCountry.Code());
var standIn = new NoLeaderboardService(devBuild ? MySamplePage : null);   // null: no board
var service = PlayGamesLeaderboards.CreateOr(standIn, settings, targets, enabled: !botPlaying);
var submitter = new LeaderboardSubmitter(service, new PlayerPrefsUnsentScoreStore("MyGameLeaderboardUnsent"), targets);
// As each run starts:
submitter.SendKept();
```

`PlayGamesLeaderboards.CreateOr` starts Play Games only on an Android device whose build's world board has an id;
everywhere else it returns the stand-in. The stand-in's sample page, given one, lets the scoreboard be tried
without a device.

`LeaderboardSettings` also reads its fields under underscore-prefixed names (`_liveBoardId` for `liveBoardId`, and so
on), so a settings asset saved with that naming keeps its ids once its script reference points at the package's.

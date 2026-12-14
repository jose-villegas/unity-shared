# unity-shared

Unity packages shared by Balloon Party and Lunar Deploy, one per folder under `Packages/`. MIT licensed (see `LICENSE`).

| Package | What it is |
|---|---|
| [`com.sharedkit.leaderboards`](Packages/com.sharedkit.leaderboards/README.md) | World and country leaderboards over Google Play Games, with scores kept until sent |

## Using a package

Add it to the game's `Packages/manifest.json` by git URL, pinned to a release tag:

```json
"com.sharedkit.leaderboards": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.leaderboards#leaderboards/v0.1.0"
```

To run a package's tests in the game, list it under `testables` in the same manifest.

To work on a package from inside a game, point the manifest at a local checkout instead
(`"file:C:/Users/.../unity-shared/Packages/com.sharedkit.leaderboards"`), and switch back to the tag before
committing the game.

## Rules for a shared package

- Runtime code uses plain `Task` and C# events: no UniTask, UniRx, VContainer or MessagePipe, which only one of the
  games uses. A game that wants them wraps the package at its edge.
- Nothing game-specific: no names, sample data, PlayerPrefs keys, ids or art. The game passes them in.
- Logging goes through `Debug`.
- Every file and folder has its `.meta` committed: Unity can't write them in a package fetched from git.
- A release is a tag `<package>/v<version>`, matching `version` in its `package.json`.

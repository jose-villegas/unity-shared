# unity-shared

Small Unity packages, one per folder under `Packages/`, each installed on its own by git URL. MIT licensed (see `LICENSE`).

| Package | What it is |
|---|---|
| [`com.sharedkit.leaderboards`](Packages/com.sharedkit.leaderboards/README.md) | World and country leaderboards over Google Play Games, with scores kept until sent |
| [`com.sharedkit.localization`](Packages/com.sharedkit.localization/README.md) | Text in many languages from plain-text tables, with plurals, the device's language picked automatically, self-updating TextMesh Pro labels and fallback fonts for other scripts |

## Using a package

Add it to the project's `Packages/manifest.json` by git URL, pinned to a release tag:

```json
"com.sharedkit.leaderboards": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.leaderboards#leaderboards/v0.1.1"
```

To run a package's tests in the project, list it under `testables` in the same manifest.

To work on a package from inside a project, point the manifest at a local checkout instead
(`"file:../../unity-shared/Packages/com.sharedkit.leaderboards"`), and switch back to the tag before
committing the project.

## Rules for a shared package

- Runtime code uses plain `Task` and C# events, with no third-party dependencies such as UniTask, UniRx, VContainer
  or MessagePipe. A project that uses them wraps the package at its edge.
- Nothing project-specific: no names, sample data, PlayerPrefs keys, ids or art. The project passes them in.
- Logging goes through a hook the project can route, writing to `Debug` until it does.
- Every file and folder has its `.meta` committed: Unity can't write them in a package fetched from git.
- A release is a tag `<package>/v<version>`, matching `version` in its `package.json`.

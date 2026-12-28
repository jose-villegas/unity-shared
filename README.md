# unity-shared

Small Unity packages, one per folder under `Packages/`, each installed by git URL, some together with another one that
their README names. MIT licensed (see `LICENSE`), except `com.google.play.games`, Google's Apache 2.0 plugin, and the [Baiyuandian branding](Packages/com.sharedkit.baiyuandian/LICENSE.md).

| Package | What it is |
|---|---|
| [`com.google.play.games`](Packages/com.google.play.games/README.md) | Google's Play Games plugin for Unity 2.3.0 as a package, its post-build dialog a warning |
| [`com.sharedkit.ads`](Packages/com.sharedkit.ads/README.md) | Full-screen ads through AdMob, a short one or a rewarded one, kept loaded, with the rules for what passing or earning with an ad takes |
| [`com.sharedkit.baiyuandian`](Packages/com.sharedkit.baiyuandian/README.md) | The studio logo, speech and cached build-time render for the shared intro player |
| [`com.sharedkit.base`](Packages/com.sharedkit.base/README.md) | Small parts other packages build on, each in an assembly of its own. So far: logging through one hook |
| [`com.sharedkit.cheats`](Packages/com.sharedkit.cheats/README.md) | A UI Toolkit developer menu with searchable actions, live diagnostics, pinned readings and logs |
| [`com.sharedkit.haptics`](Packages/com.sharedkit.haptics/README.md) | Short vibrations for game events at the player's intensity: Android's haptic primitives, plain vibration where a phone lacks them, and the browser's on the web |
| [`com.sharedkit.introvideo`](Packages/com.sharedkit.introvideo/README.md) | A video played once as the app opens, over the first screen while it loads, and a baker that renders an HTML animation to it |
| [`com.sharedkit.leaderboards`](Packages/com.sharedkit.leaderboards/README.md) | World and country leaderboards over Google Play Games: scores kept until sent, a scoreboard's logic, and a script that makes the country boards |
| [`com.sharedkit.localization`](Packages/com.sharedkit.localization/README.md) | Text in many languages from plain-text tables, with plurals, the device's language picked automatically, self-updating TextMesh Pro labels, fallback fonts for other scripts and a snapping language list for uGUI and UI Toolkit |
| [`com.sharedkit.odometer`](Packages/com.sharedkit.odometer/README.md) | Rolling digits and state icons for UI Toolkit and integer counters for TextMesh Pro |
| [`com.sharedkit.persistence`](Packages/com.sharedkit.persistence/README.md) | Saves whole typed documents and settings through one small backend that can be exchanged: files, PlayerPrefs, memory or a game's own server, with a fake one and contract tests for it |
| [`com.sharedkit.press`](Packages/com.sharedkit.press/README.md) | UI Toolkit controls that give way under a finger like soft clay, and panels that land the same way |
| [`com.sharedkit.sound`](Packages/com.sharedkit.sound/README.md) | One-shots with voice limits and priorities, loops that fade and carry on across scenes, a saved volume per group, and a tap for every UI Toolkit button |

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

These hold for the general-purpose packages. `com.google.play.games` is Google's code. `com.sharedkit.baiyuandian` owns the shared studio branding.

- Runtime code uses plain `Task` and C# events, with no third-party dependencies such as UniTask, UniRx, VContainer
  or MessagePipe. A project that uses them wraps the package at its edge.
- Nothing project-specific: no names, sample data, PlayerPrefs keys, ids or art. The project passes them in.
- Logging goes through a hook the project can route, writing to `Debug` until it does.
- Every file and folder has its `.meta` committed: Unity can't write them in a package fetched from git.
- A release is a tag `<package>/v<version>`, matching `version` in its `package.json`.

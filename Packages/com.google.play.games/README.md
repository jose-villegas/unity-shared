# Google Play Games plugin

Google's [Play Games plugin for Unity](https://github.com/playgameservices/play-games-plugin-for-unity), 2.3.0,
under its own licence, Apache 2.0 (`LICENSE.md`), not the repo's MIT. It is here so a project installs it by git URL
like the other packages, rather than keeping its own copy under `Assets/`.

## Changes from Google's 2.3.0

- `Editor/GPGSPostBuild.cs`: an Android build of a project whose Play Games setup isn't done yet logs a warning
  instead of opening the plugin's modal dialog, which stopped every build until it was dismissed.
- `package.json`: no dependency on `com.google.external-dependency-manager`. The plugin needs the External Dependency
  Manager to fetch its Android libraries, but a project may have it from Unity's registry
  (`com.unity.external-dependency-manager`) or from OpenUPM (`com.google.external-dependency-manager`), and a pinned
  one would clash with either. Add one of them to the project.
- The version is `2.3.0-patch.<n>`, its release tag `playgames/v2.3.0-patch.<n>`.

Everything else, the `.meta` files and their GUIDs included, is Google's, so a project moving from a copy under
`Assets/GooglePlayGames/com.google.play.games` to this package keeps its references.

## What stays in the project

The plugin's setup (Window > Google Play Games > Setup > Android setup) writes the project's own files, which stay
in the project: `Assets/GooglePlayGames/Resources/PlayGamesSettings.asset`, the
`Assets/Plugins/Android/GooglePlayGamesManifest.androidlib` it generates, and `ProjectSettings/GooglePlayGameSettings.txt`.

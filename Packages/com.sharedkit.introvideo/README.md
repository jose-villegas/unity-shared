# Intro Video

A video played once as the app opens, a studio's logo say, over the first screen while it loads behind it; and a
baker that renders an HTML animation to that video.

- **Playing.** `IntroVideo` plays its clip at the app's first opening of a scene with it, and not again that
  launch. Its backdrop hides the screen and takes its taps until the video goes; the picture shows from its first
  frame, as large as the screen holds it whole. It doesn't play on the web, where a clip can't play from the build
  and no sound may play before the first tap. If the first frame isn't ready in 10 s, or the video hasn't ended a
  second after the clip's length from there, it goes anyway (a phone can take seconds to ready its decoder while the
  game loads). `Ended` is raised once when it goes.
- **The game's part.** A game subclasses `IntroVideo` to say when else not to play (`ShouldPlay`: a benchmark, a bot)
  and to route `Sound`, the AudioSource the video's sound plays through: its mixer group, or its volume.
- **Refresh rate.** A subclass can override `PlaybackRefreshRate` to request a refresh rate for the intro.
  The player sets `Application.targetFrameRate` at playback start, and uses one VBlank per frame on desktop.
  It restores each prior setting on completion, timeout, error, disable, scene unload or quit, unless the
  game has changed that setting during the intro. Disable, unload and quit restore silently. A subclass that
  overrides `OnDisable` or `OnApplicationQuit` must call the base method. The default leaves frame pacing to the game.
  Set the game's own rate before the intro or in `Ended`, since a value equal to the intro's request is treated as the intro's.
  Disabling the intro ends it permanently without raising `Ended`.
- **Building it.** `IntroVideoBuilder.BuildInto<T>(scenePath, clip, layout, wire)` (editor only) builds the intro into
  a scene, replacing one built before, lets `wire` hook it to the game's objects, and saves the scene.
  `IntroVideoLayout` holds the root's name, the canvas's sorting order (over every other canvas of the first
  screen) and the backdrop's colour (the video's edges' colour, so the picture runs into it).
- **Logging** goes through `IntroVideoLog.Warn`, which the game may point at its own logger; by default it goes to
  the Unity console.

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.IntroVideo` | `IntroVideo`, `IntroVideoLog` |
| `Shared.IntroVideo.Editor` | `IntroVideoBuilder`, `IntroVideoLayout` |
| `Shared.IntroVideo.Tests` | EditMode tests |

## Wiring it in a game

For a video generated at build time, override `SetSource(VideoPlayer)` to assign a URL and return whether playback can proceed. `TrySetFallbackSource` can assign a second URL after an error before the first picture, within the original startup deadline. If several rates are available, choose the source before playback and prefer a display rate that is a multiple of the clip's rate. The [Baiyuandian package](../com.sharedkit.baiyuandian/README.md) supplies the studio animation and build integration.

```csharp
// The game's own intro: when not to play, and where its sound goes.
public sealed class StudioIntro : IntroVideo
{
    protected override bool ShouldPlay() => !BenchmarkRequested;

    protected override void Start()
    {
        Sound.volume = SavedEffectsVolume;
        base.Start();
    }
}

// An editor menu item or build step:
var layout = IntroVideoLayout.Default;
layout.Name = "StudioIntro";
IntroVideoBuilder.BuildInto<StudioIntro>("Assets/Scenes/Start.unity",
    AssetDatabase.LoadAssetAtPath<VideoClip>("Assets/Art/Intro.mp4"), layout);
```

## Baking a video from an HTML animation

`Tools~/bake.js` opens a page in headless Chrome, holds it at each frame's time, captures the frame, and has ffmpeg
join the frames, with the sound if given, into an MP4. It needs Node 22 or later (its own WebSocket and fetch, so no
packages), Chrome (`CHROME` says where, if not in Program Files) and ffmpeg (`FFMPEG`, if not on the path). Unity
doesn't import the `Tools~` folder; run it from the package (`Library/PackageCache/com.sharedkit.introvideo@*/Tools~/`)
or a checkout of this repo:

```bash
node bake.js page.html --out baked --name intro --sound sound.wav [--fps 60] [--size 1080x1920] [--crf 14]
node bake.js page.html --out baked --name intro --sound sound.wav --mux   # the frames baked already, joined again
```

It writes `baked/frames/0000.png`, ... and `baked/intro.mp4`. The page opens from disk, so all it draws must load from
there or be packed into it. Every `<img>` and SVG `<image>` is decoded before the first frame. The page defines:

```js
window.bake = {
  prepare(width, height) { /* hide the page's controls, lay it out at that size */ return lengthInMs; },
  at(ms) { /* draw the animation as it is ms in; may return a promise */ },
};
```

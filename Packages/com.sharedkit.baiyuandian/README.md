# Baiyuandian · 百元店

Install both Git dependencies in `Packages/manifest.json`:

```json
"com.sharedkit.introvideo": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.introvideo#introvideo/v0.3.0",
"com.sharedkit.baiyuandian": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.baiyuandian#baiyuandian/v0.2.0"
```

1. Put `Packages/com.sharedkit.baiyuandian/Runtime/Studio.unity` first in the build's scene list.
2. Subscribe to `StudioOpening.FinishedChanged` and check `StudioOpening.Finished` after subscribing in case it has already finished.
3. On `Finished`, unsubscribe and launch your own game scene. If a clip played, the studio holds its last picture and black backdrop through the first frame of the next loaded scene, including an additive scene. The canvas keeps its original order until that load, then switches off immediately at the end of the frame. If no scene takes over within five seconds of `Finished`, the studio removes the picture and logs a warning. WebGL and a missing Editor preview finish without playing.

The scene handles its own picture and audio, with no skip input. The picture uses 50% of its fitted width and height in landscape and the full fit in portrait. Existing games can temporarily keep the embedded component through **Tools → Baiyuandian → Add intro to active scene** while migrating. Upgrade `baiyuandian` and `introvideo` together. The extra clips add about 3 MB to the build. An embedded component's `Ended` event is silent on disable and teardown; the standalone scene signals `Finished` when disabled during playback or preparation, and stays silent when the app quits.

The first player build renders the original SVG animation with its mixed speech and door sound at 1920 × 1080 in 60, 90 and 120 fps. It needs Node 22+, Chrome and ffmpeg with libx264 and AAC. Set `NODE`, `CHROME` and `FFMPEG` to executable paths if needed. Chrome defaults to its Windows Program Files location.

The player picks the fastest clip at or below the available display rate that the Android decoder can sustain. At fixed 144 or 165 Hz it uses 120 fps: frame repeats are uneven, but motion is sampled twice as finely as at 60 fps. On Android it prefers a same-resolution mode that gives the chosen clip an even cadence. If a high-rate clip errors before its first picture, playback retries once at 60 fps within the original startup deadline. Once the first picture appears, playback keeps one video and audio timeline.

- **Android:** Enable [Optimized Frame Pacing](https://docs.unity3d.com/6000.6/Documentation/Manual/class-PlayerSettingsAndroid.html). Unity uses Android Frame Pacing (Swappy) with `Application.targetFrameRate`. On Android 15 and later, high-rate playback also issues a [seamless-only frame-rate vote](https://developer.android.com/games/optimize/display-refresh-rate-change) on Unity's render surface; the intro clears it when playback ends. Android can still limit the rate. On API 29+ the package checks the preferred hardware AVC decoder's size/rate limit and published performance points, or measured frame rates if points are unavailable. Unknown high-rate decode uses 60 fps.
  A game that needs a particular surface rate sets it after `Finished`, even if it matches the intro's rate. If a different surface takes over during playback, the intro clears its vote on the previous surface while it is still live. The teardown targets the surface the intro voted on. If the Android UI thread hasn't claimed the clear after 250 ms, the intro warns once and abandons the write: a late callback cannot know whether the game or Swappy already voted on Unity's shared surface. If a claimed clear hasn't returned after one second, the intro warns and still finishes; that in-flight clear may take effect later. Debug builds log one outcome for the intro vote. Destroying the intro GameObject does not destroy Unity's shared surface.
- **iOS:** Enable **Enable ProMotion Support** in Player settings and verify the exported `Info.plist` sets `CADisableMinimumFrameDurationOnPhone` to `true`. A ProMotion device can then report 120 Hz.
- **Desktop:** Playback uses the current display refresh rate with VSync. The game's target frame rate and VSync settings are restored when the intro leaves.

The cache lives under the user's local application data in `SharedKit/Baiyuandian`. Set `BAIYUANDIAN_CACHE` for a CI cache directory. Builds hash the relative names and contents of `Source~` and the shared `bake.js`, then cache each rate under that fingerprint. A warm cache works without the rendering tools. Builds add the MP4s to StreamingAssets; no generated video belongs in Git.

For Play Mode, use **Tools → Baiyuandian → Bake preview** once or build a player. The Editor uses the 60 fps preview. Git packages are read-only: if the Editor refuses to open the package scene, use a writable local checkout of the same package revision for the preview and open `Runtime/Studio.unity` there. Keep the Git pin in the game's normal manifest. A missing or outdated preview finishes without playback. See [branding terms](LICENSE.md).

# Baiyuandian · 百元店

Install both Git dependencies in `Packages/manifest.json`:

```json
"com.sharedkit.introvideo": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.introvideo#introvideo/v0.3.0",
"com.sharedkit.baiyuandian": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.baiyuandian#baiyuandian/v0.2.0"
```

In the first scene use **Tools → Baiyuandian → Add intro to active scene**, then save. Include an AudioListener. Keep menu input disabled while the intro is active. The shared player shows the video once per launch and skips WebGL. The picture uses 50% of its fitted width and height in landscape and the full fit in portrait. The black backdrop always fills the screen.

The first player build renders the original SVG animation with its mixed speech and door sound at 1920 × 1080 in 60, 90 and 120 fps. It needs Node 22+, Chrome and ffmpeg with libx264 and AAC. Set `NODE`, `CHROME` and `FFMPEG` to executable paths if needed. Chrome defaults to its Windows Program Files location.

The player picks the fastest clip at or below the available display rate that the Android decoder can sustain. At fixed 144 or 165 Hz it uses 120 fps: frame repeats are uneven, but motion is sampled twice as finely as at 60 fps. On Android it prefers a same-resolution mode that gives the chosen clip an even cadence. If a high-rate clip errors before its first picture, playback retries once at 60 fps within the original startup deadline. Once the first picture appears, playback keeps one video and audio timeline.

- **Android:** Enable [Optimized Frame Pacing](https://docs.unity3d.com/6000.6/Documentation/Manual/class-PlayerSettingsAndroid.html). Unity uses Android Frame Pacing (Swappy) with `Application.targetFrameRate`. On Android 15 and later, high-rate playback also issues a [seamless-only frame-rate vote](https://developer.android.com/games/optimize/display-refresh-rate-change) on Unity's render surface; the intro clears it when playback ends. Android can still limit the rate. On API 29+ the package checks the preferred hardware AVC decoder's size/rate limit and published performance points, or measured frame rates if points are unavailable. Unknown high-rate decode uses 60 fps.
- **iOS:** Enable **Enable ProMotion Support** in Player settings and verify the exported `Info.plist` sets `CADisableMinimumFrameDurationOnPhone` to `true`. A ProMotion device can then report 120 Hz.
- **Desktop:** Playback uses the current display refresh rate with VSync. The game's target frame rate and VSync settings are restored when the intro leaves.

The cache lives under the user's local application data in `SharedKit/Baiyuandian`. Set `BAIYUANDIAN_CACHE` for a CI cache directory. Builds hash the relative names and contents of `Source~` and the shared `bake.js`, then cache each rate under that fingerprint. A warm cache works without the rendering tools. Builds add the MP4s to StreamingAssets; no generated video belongs in Git.

For Play Mode, use **Tools → Baiyuandian → Bake preview** once or build a player. The Editor uses the 60 fps preview. A missing or outdated preview skips the intro. See [branding terms](LICENSE.md).

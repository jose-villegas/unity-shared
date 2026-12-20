# Baiyuandian · 百元店

Install both Git dependencies in `Packages/manifest.json`:

```json
"com.sharedkit.introvideo": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.introvideo#introvideo/v0.2.0",
"com.sharedkit.baiyuandian": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.baiyuandian#baiyuandian/v0.1.2"
```

In the first scene use **Tools → Baiyuandian → Add intro to active scene**, then save. Include an AudioListener. Keep menu input disabled while the intro is active. The shared player shows the video once per launch and skips WebGL. The picture uses 50% of its fitted width and height in landscape and the full fit in portrait. The black backdrop always fills the screen.

The first player build renders the original SVG animation with its mixed speech and door sound at 1920 × 1080, 60 fps. It needs Node 22+, Chrome and ffmpeg with libx264 and AAC. Set `NODE`, `CHROME` and `FFMPEG` to executable paths if needed. Chrome defaults to its Windows Program Files location.

The cache lives under the user's local application data in `SharedKit/Baiyuandian`. Set `BAIYUANDIAN_CACHE` for a CI cache directory. Builds hash the relative names and contents of `Source~` and the shared `bake.js`, including render settings, then add the resulting MP4 to StreamingAssets for that build. A warm cache works without the rendering tools. No generated video belongs in Git.

For Play Mode, use **Tools → Baiyuandian → Bake preview** once or build a player. A missing or outdated preview skips the intro. See [branding terms](LICENSE.md).

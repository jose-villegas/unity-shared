# Sound

A game's sounds: one-shots that don't pile up, loops that carry on from scene to scene, a saved volume for each group
of sounds, and a tap for every UI Toolkit button.

- **Sounds.** A `Sound` is a clip and how it behaves, serialized where the game tunes it: its volume, pitch variation,
  fades, the seconds between two plays (`Spacing`), how many sound at once (`Voices`) and how important it is
  (`Priority`).
- **Playing.** A game keeps one `SoundPlayer` for as long as it runs. `Play` returns a `SoundHandle` for stopping the
  sound or changing its volume and pitch. Once that play is over the handle does nothing, whatever has its voice by
  then. A sound without a clip, or whose clip failed to load, is silent.
- **Voices.** A sound at its own limit replaces its oldest. With every voice taken, a new sound replaces the least
  important one that is no more important than it, else it is dropped: give what must be heard a higher `Priority`, and
  a frequent sound never cuts it off. A loop keeps its voice until it is stopped.
- **Loops.** A loop plays once, however many times it is asked for, and is known by its clip. Each scene can ask for the
  ambience, with settings of its own, and it carries on. Stopped and asked for again while it fades, it comes back up
  from where it is. How clean the seam is depends on the clip: cut it to loop, and don't make it from an MP3, which
  pads its ends.
- **Volumes.** Each group has one, 0 to 1, read from the game's `IVolumeStore` at the start and saved on every change.
- **Time.** Spacing and fades run in unscaled time, whatever the game's speed. While `AudioListener.pause` is on,
  fades hold and no sound ends.
- **Loading.** A clip not loaded yet starts loading when played: a loop starts once it has, a one-shot is dropped rather
  than heard late. `Load` loads clips ahead and says how far along they are, which the web needs.
- **Allocation.** None per frame, and none per play once each sound has played. The first play makes the voices.
- **Logging** goes through `SoundLog.Warn`, which the game may point at its own logger; by default it goes to the Unity
  console.

What to play and when stays in the game: its events, music, scales and echoes. `Play` takes a pitch, a pan, a clip to
play instead and a start on the audio clock (`startAt`), and `TryGetSource` lends the `AudioSource` a sound plays on, to
read its position or route it to a mixer group.

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.Sound` | `SoundPlayer`, `Sound`, `SoundHandle`, `IVolumeStore`, `SoundLog` |
| `Shared.Sound.UIToolkit` | `ButtonTaps`; only in a project with the UI Toolkit module |
| `Shared.Sound.Tests` | EditMode tests, which run in Play Mode |

## Wiring it in a game

One player, kept by the game rather than by a scene, and the volumes in the game's own save:

```csharp
public static class GameSound
{
    private static SoundPlayer player;

    public static SoundPlayer Player => player ??= new SoundPlayer(16, new Volumes(), "Effects", "Ambience");

    private sealed class Volumes : IVolumeStore
    {
        public float Load(string group, float fallback) => PlayerPrefs.GetFloat("Volume." + group, fallback);

        public void Save(string group, float volume) => PlayerPrefs.SetFloat("Volume." + group, volume);
    }
}
```

A one-shot, quiet and often, and one that must be heard:

```csharp
[SerializeField] private Sound spark = new() { Volume = 0.4f, PitchVariation = 0.05f, Spacing = 0.06f, Voices = 3 };
[SerializeField] private Sound alarm = new() { Priority = 10 };

public void OnSpark() => GameSound.Player.Play(spark);

public void OnDanger() => GameSound.Player.Play(alarm);
```

A loop across scenes. Every scene that wants it asks for it as it opens, and none stops it as it closes:

```csharp
[SerializeField] private Sound ambience = new() { Group = "Ambience", Loop = true, FadeIn = 2f, FadeOut = 2f };

private void Start() => GameSound.Player.Play(ambience);
```

A loop that follows something, such as an engine:

```csharp
private SoundHandle engine;

public void OnStart() => engine = GameSound.Player.Play(hum);

public void OnThrottle(float throttle) => GameSound.Player.SetVolume(engine, throttle, 0.2f);

public void OnStop() => GameSound.Player.Stop(engine);
```

A volume slider:

```csharp
slider.SetValueWithoutNotify(GameSound.Player.GetVolume("Ambience"));
slider.RegisterValueChangedCallback(change => GameSound.Player.SetVolume("Ambience", change.newValue));
```

A tap for every button of a document, the ones added later included:

```csharp
private ButtonTaps taps;

private void OnEnable() => taps = new ButtonTaps(document.rootVisualElement, () => GameSound.Player.Play(tap));

private void OnDisable() => taps.Dispose();
```

`ButtonTaps` follows the buttons' own `clicked`, so a disabled button or a finger sliding off makes no tap. Make one
for each root, and none for a root inside another, whose buttons would tap twice. A button whose `clickable` is replaced
after its first press is no longer followed.

Waiting for clips at a loading screen:

```csharp
while (GameSound.Player.Load(sounds) < 1f)
{
    await Awaitable.NextFrameAsync();
}
```

# Haptics

Short vibrations for a game's events, scaled by the player's intensity setting.

- **Pulses.** A `HapticPulse` is one vibration: its `Primitive` (the feel: a tick, a click, a thud, a swell, a
  blast), its `Strength` at full intensity, and its length in `Milliseconds`. A game keeps one per event, serialized
  where it tunes them.
- **Patterns.** A `HapticPattern` is several pulses one directly after the other, felt as one, such as a low tick that
  ends in a click. Make each once and keep it, as a device keeps the effects it made for it.
- **Playing.** `Haptics.Play(pulse)` plays it at `Strength × Intensity`; an `Intensity` of 0 turns haptics off. A
  pulse weaker than one still running is dropped, so a stream of light ticks never cuts a heavy knock short, and a
  stronger one replaces it. A pattern counts as its strongest pulse, for as long as all of them together. What must
  always be felt, such as a refusal, plays with `urgent: true`: it replaces whatever runs, and only another urgent one
  cuts it short. A pulse runs for its `Milliseconds`, or for as long as the motor takes if that is more and Android says
  so (12 and later). Call all of it on the main thread. `Supported` says whether the device can vibrate, for a game to hide its setting where it
  can't.
- **Few levels.** A light primitive scaled down may not be felt at all. A game that offers a few levels, such as soft and
  normal, gives each its own pulses, chosen by hand on a phone, and leaves `Intensity` at 1; 0 stays off.
- **Android.** A pulse plays as Android's haptic primitive where the phone has it (Android 11 and later, `Thud`, `Spin`
  and `LowTick` from 12, on a motor that supports it). Those have lengths of their own; a `Blast`, a strong punch fading away, and a `Swell`, a rise to
  its end, are made here and last as long as their pulse, to the nearest 25 ms, on a motor with more than one
  strength. A pulse the phone can't play that way is a one-shot of its length at its strength, else (a motor with one
  strength) a plain vibration, shortened for a weaker pulse, and before Android 8 one of its length. A pattern is one
  composition where the phone has all its primitives, else one waveform of its pulses' lengths and strengths, else one
  plain vibration, shortened for weaker pulses. Effects are made once and kept, so a
  pulse allocates nothing. Pulses play as media vibrations (a game's audio usage before Android 13). Android files
  the answer to a tap as touch feedback, which a phone with Touch feedback off drops; as media, a game's buttons still
  vibrate there. So players who want none need the game's own setting. From Android 13 on, the phone's setting for media
  vibration applies too, and a phone may drop vibrations while it saves battery. The package's
  Android library adds the `VIBRATE` permission to the app's manifest.
- **The web.** The browser's `navigator.vibrate`, on a touch screen whose browser has it (Android's, not iOS
  Safari's), after the player's first tap. It has one strength, so a weaker pulse is a shorter one, and a pattern is
  one vibration as long as its pulses together.
- **Elsewhere** nothing plays and `Supported` is false. In the Editor `Supported` is true and nothing plays, so a
  game's settings show as on a phone.
- **The setting** is the game's to keep: the package holds `Intensity` while the game runs and saves nothing.
- **Logging** goes through `HapticsLog.Warn`, which the game may point at its own logger; by default it goes to the
  Unity console. A vibrator that can't be reached or refuses a pulse is logged once and haptics stay off.

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.Haptics` | `Haptics`, `HapticPulse`, `HapticPattern`, `HapticPrimitive`, `IHapticsOutput`, `HapticsOutputs`, `SilentHapticsOutput`, `HapticsLog` |
| `Shared.Haptics.Tests` | EditMode tests |

## Wiring it in a game

```csharp
public sealed class GameHaptics : MonoBehaviour
{
    [SerializeField] private HapticPulse hit = new(HapticPrimitive.Thud, 1f, 60);
    [SerializeField] private HapticPulse pickup = new(HapticPrimitive.QuickRise, 0.6f, 40);

    private readonly Haptics haptics = new();

    private void Awake()
    {
        haptics.Intensity = PlayerPrefs.GetFloat("HapticIntensity", 1f);
    }

    // The intensity slider: hidden where the device can't vibrate, a pulse at the new strength as it moves.
    public void SetIntensity(float value)
    {
        haptics.Intensity = value;
        PlayerPrefs.SetFloat("HapticIntensity", value);
        haptics.Play(hit);
    }

    public void OnHit() => haptics.Play(hit);
}
```

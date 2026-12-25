# Changelog

## 0.3.0

- Patterns: several pulses one directly after the other, played as one vibration.
- Urgent pulses, such as a refusal: they replace whatever runs, and no ordinary one cuts them short.
- Fixed: on Android 11 the first `LowTick`, `Thud` or `Spin` could switch haptics off until the game was started again. That
  version doesn't know these three but says it does. They now play as plain vibrations there. 0.2.0 has this fault too.
- A running pulse is kept from weaker ones for as long as the phone's motor really takes, where Android says so (12 and
  later), and not only for its `Milliseconds`.
- `Play(new(...))` without a type no longer compiles, as it could mean a pulse or a pattern: write
  `Play(new HapticPulse(...))`.
- An output of your own keeps working. Until it plays patterns itself, it gets each as one pulse, the strongest, for the
  whole length.
- A composition that can't be made plays as a plain vibration instead of switching haptics off.

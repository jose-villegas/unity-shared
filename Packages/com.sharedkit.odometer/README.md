# Odometer

Unity 6000.6 or later. Install `com.sharedkit.odometer` from `https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.odometer#odometer/v0.1.1`.

## UI Toolkit

- `new NumberDrum(label)` rolls changed digits on a single line of plain text. Call `Show("99%", -1)` to roll down, `Show("100%")` to roll up or pass `0` to snap. Currency, punctuation and units stay still. The label immediately holds the latest string.
- `new IconDrum(host, first, second)` rolls between two overlapping child elements. Size the host, clip overflow and position both faces absolutely to fill it. `Show(false)` selects the first, `Show(true)` the second. Pass `animate: false` to snap.

Create these bindings when the view opens and dispose them when it closes. Each accepts an optional duration in real seconds. Initial values appear immediately.
Removing the view from its panel stops a roll. When the view returns, it shows the latest value immediately, including any changes made while it was away.
Disposing an `IconDrum` after its view has left the panel leaves both faces in their final positions for reuse.

## TextMesh Pro

Attach `RollingCounter` beside a TMP label and call `SetThousands(int)` for a smoothly tracked integer. Configure separators, digit timing, monospace width and travel in the Inspector. `ShowPlaceholder("--")` cancels a roll; the next value appears immediately. `CounterFormat.Write` also formats plain integer labels into reusable buffers.

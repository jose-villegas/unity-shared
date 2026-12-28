# Press

UI Toolkit controls that give way under a finger like soft clay: quickly in, a little wider as they get flatter, with a
hollow where the finger is, slowly back and never past their shape. A panel that has just unfolded can land the same way.

```csharp
presses = new Presses(root, feel, off);          // both PressFeel, serialized where the game tunes them
presses.Pressed += (control, source) => { };     // the moment for a haptic
presses.Locked += (control, source) => { };      // a short tap released on a disabled control
presses.Moved += (control, level) => { };        // how far in it is, 0 at rest, to colour by
presses.Refuse();                                // the game said no: back quickly; or Refuse(control)
presses.Land(background, landing, Growth.Up);    // a panel arrived; play its sound and haptic beside this call
presses.Dispose();
```

One `Presses` per root covers every `Button` and slider under it, also those added later. It only follows: a control does
its work exactly when it would without it, and nothing around it moves, as only its scale changes. The package knows no
sound or haptic.

| Class | On | What it does |
|---|---|---|
| `press` | Any other element | Gives way too |
| `press-none` | A control or a parent | Left alone |
| `press-face` | A child of a control | Gives way in place of the whole control, for one that scales by itself |
| `press-slides` | An area the game slides itself | Treated like a `ScrollView`: moving a finger lets go, and `Pressed` waits for a rest or a tap |
| `pressed` | Set by the package | On a control while it is pressed in, for a style sheet to colour |

- **At the edge of a list** a control swells to the free side only, as the list would cut off the other.
- **Lengths are points**, not shares, so a large panel moves no more than a small button.
- **The hollow** is drawn on the control itself, above its background and below its words and children, so lists cut it off
  and it needs no element, texture or draw call of its own. A `background-image` counts as background and lies under it. A key or gamepad leaves none. `Dent = 0` switches it off. Its
  colours blend differently in a linear and a gamma project; tune them in yours.
- **Landing:** only the edge the panel grew towards moves, most in its middle. The panel draws its background bent while it
  lands: the colour, the lower border and the rounding, no image and no other border. Without `overflow: hidden`, which
  would cut off what runs on. The unfolding before it should arrive with some speed left; slowing to a stop first makes two
  movements of one.
- **Reduced motion:** leave out `Land`, and the unfolding before it. Keep the press: it is small, stays under the finger
  and says that the tap was heard.
- **Leaving the screen during a press** changes no style or class while it detaches. The press stops there, and the control or
  landing panel gets its shape and colours back normally in the first frame after; `Moved` reports 0 then too. A control
  that is moved to another root meanwhile stays pressed in until the first screen returns or its `Presses` is disposed.
- **Never call `Dispose` or `LetGo` from a `DetachFromPanelEvent` callback:** they put styles and classes right at once.
- **Create it after the game's own callbacks on the root.** One that stops a pointer down there keeps it from pressing.
- **Locked taps** report on release within 0.45 seconds, even without an `off` animation. A slide, a second finger on the
  same panel, an unlock or a cancelled press gives no report. A locked tap does not activate the control.
- **Taps on the upper edge** still count: the edge sinks only as far as the finger. When a finger slides up to it, the
  package sends the panel one more move a point lower, so that Unity finds the control again; a list around the control
  sees that move too. Clicks can still be lost there when a finger jumps to the very edge in the same moment as it lifts,
  and with a second pen.
- **A control with a `scale` of its own** jumps a little when pressed, as the press moves its `transform-origin`. Give it a
  child with `press-face` instead.
- **Style sheets:** a `:active` scale or a transition on `scale` would fight it, and on a landing panel a
  transition on `background-color` too.

Needs Unity 6000.6. Add it to `Packages/manifest.json`:

```json
"com.sharedkit.press": "https://github.com/jose-villegas/unity-shared.git?path=/Packages/com.sharedkit.press#press/v0.2.0"
```

## Lists

```csharp
brake = new ListBrake(root);                     // one for each root; Dispose with the screen
```

Unity's `ScrollView` keeps its last speed when it reaches its end, and when a finger rests on it before it lifts. For a second
or two the next tap then goes to the list, and the button under it hears nothing. `ListBrake` stops that speed. A list let go while
it slides still runs out, and a tap on a moving list still only stops it. It works without `Presses`. It is made for lists that
scroll in one direction: one that scrolls in both can still take a tap when it has reached its end in only one of them. A touch
wins over a `ScrollTo` of your own that still waits for the layout: if `ListBrake` stops the list in that moment, as a finger comes
down or a rested one lifts, the `ScrollTo` is dropped.

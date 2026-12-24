# Cheats

A UI Toolkit developer menu for Unity 6000.6. Press backquote or put three fingers down to toggle it. In landscape the sheet opens at the right. In portrait drag the top handle to resize, or focus it and use Left and Right.

## Build setup

Unity enables `UNITY_ENABLE_CHECKS` in the Editor and in players using the **Debug** or **Checked** managed code variant. The Development Build checkbox alone is insufficient. A Release player omits the menu unless you explicitly add `CHEATS_IN_RELEASE` to Scripting Define Symbols. The optional adapter requires `ENABLE_INPUT_SYSTEM` and `CHEATS_INPUT_PACKAGE` (set automatically for Input System 1.0 or later). `ENABLE_LEGACY_INPUT_MANAGER` enables the fallback.

On an existing game component, guard the serialized field, menu lifetime and registrations together:

```csharp
#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
[UnityEngine.SerializeField] private Shared.Cheats.CheatSkin skin;
private Shared.Cheats.CheatMenu menu;
private System.IDisposable scene;
#endif
```

Assign `Look/Default.asset` in the Inspector. Keep all menu assets outside `Resources`, StreamingAssets, preloaded assets and other unconditional references so a normal Release can strip them. If you have an assembly definition, reference `Shared.Cheats` from a game integration assembly with the same constraint.

To check stripping, add `com.sharedkit.cheats` to the project's `testables`, set `CHEATS_CHECKED_APK` to the path of a Checked ARM64 IL2CPP APK built with the Input System, and run the explicit Edit Mode test `Shared.Cheats.Tests.GestureTests.CheckedPlayerContainsInputAdapter`. It checks the startup list, metadata and native library.

For your own look, use **Create → Cheats → Skin**, set Defaults to `Look/Default.asset` and add a Style sheet. It loads last: override the `.cheats` colour variables, font or individual classes from `Look/Menu.uss`. Replace specific UXML slots in Overrides. A missing named part logs a warning and keeps the inherited template. Panel settings are cloned at runtime. Skip documents for which `CheatMenu.Owns(document)` returns true when applying game-wide scaling.

## Register controls

Create one menu on the main thread in Play Mode. Guard `using Shared.Cheats;` and the following code with the same defines as the fields. In your startup method:

```csharp
menu = CheatMenu.Create(skin, new CheatOptions { UiPercent = 115 });
menu.Opened += HoldInput;
menu.Closed += ReleaseInput;
```

Register each scene when it loads. A batch needs unique, stable IDs. The four built-in readings use `system.frame`, `system.memory`, `system.build` and `system.device`.

```csharp
scene = menu.Register(
    new CheatRow("restart", "Run", "Restart", "test").Button(Restart),
    new CheatRow("step", "Run", "Advance", "test", "clock")
        .Stepper("Steps", () => steps, n => steps = n, 1, 100)
        .Button("Advance", () => Advance(steps)),
    Diagnostic.Reading("count", "Scene", "Objects", text => text.Append(count)),
    Diagnostic.Overlay("paths", "Scene", "Paths", new[] { "Off", "All" },
        () => mode, SetMode));
```

Dispose the registration on scene unload. Keep the menu until shutdown:

```csharp
private void UnloadScene() => scene?.Dispose();
private void OnDestroy() => menu?.Dispose();
```

### Screens

`Register` adds entries for every screen. `Enter` adds a screen's own and makes it the current one until you dispose the handle:

```csharp
private void OnEnable() => screen = menu.Enter("Map", new CheatRow("reveal", "World", "Reveal all").Button(Reveal));
private void OnDisable() => screen?.Dispose();
```

- The current screen comes first with its name as heading, then the general entries under Everywhere. Other screens are not shown and their getters are not called.
- The screen entered last covers the ones before it. Leaving it brings back the one below, so an overlay needs no extra code. Entries entered under the same name are shown together.
- A change keeps an open sheet, the search, the stars and the input hold. Each screen has its own scroll position, folds and tag. Stars and chips of another screen stay stored and return with it. A number still being typed into a row is dropped.
- IDs are unique across all screens still entered, and `Enter` throws on a duplicate. Dispose the old handle before you enter the same screen again. `Enter` with a name alone is fine for a screen without entries.
- A screen that loads while the menu is open gets no `Opened` of its own. Keep a flag from `Opened` to `Closed`, and start the new screen with its input held while the flag is set.

The magnifier opens search and tags. Search matches a row's name and combines with one tag. Press the magnifier again to clear the filter and hide the field. Starred actions come first. Star a reading to keep it on screen as a non-interactive chip while closed. The package saves nothing. For persistent stars call `menu.RestoreStars(savedIds)` at startup, even before scenes register. Save a copy in the game's own store with `menu.Closed += () => SaveStars(menu.ExportStars());`.

- Chain controls to stack them. Use `.Inline(line => line.Button(...).Switch(...))` to share a wrapping line. Buttons, switches and labels can take live captions.
- `Choice` and `Dropdown` read and set a selected index. `Buttons` runs an action by index on **every** press. Use it for presets that can be repeated.
- `Stepper` supports signed integers, delayed text entry and press-and-hold. `Slider` takes optional `SliderBand` ranges in the same units; a reversed range wraps across the endpoints.
- `AnyCheatUsed` sticks after a cheat action or changed cheat value. Opening, filtering, starring, overlays, diagnostics and the log leave it alone. For visit telemetry use `Opened`.
- The menu refreshes the active tab or pins four times per unscaled second. A reading can return existing text or append to a reused `StringBuilder`. Avoid costly work in getters. The frame graph collects samples while its reading or chip is shown. Guides mark 16.7 and 33.3 ms; frames slower than 60 Hz use the warning colour.
- The log keeps the last 100 main-thread Unity messages. Errors appear first. Expand a message to see its trace, or copy both. Long messages and traces end in `[truncated]` at 4,096 and 16,384 characters respectively. Use `CheatOptions.Log` to route package warnings.

## Input ownership

The menu uses the active input backend (Input System when both are enabled) and the existing UI event routing. It creates a separate UI Toolkit panel above ordinary UI Toolkit and uGUI screens. Set `CheatOptions.SortingOrder` above your top canvas. The sheet picks touches; uncovered space and chips pass them through. Set `UiPercent` from 100 to 130 at any time. `Dpi` overrides density for a simulator.

To keep pins clear of your HUD, set `CheatOptions.ChipArea` to return the free area in normalized screen coordinates from the top left. For example, `() => new Rect(0.25f, 0.1f, 0.75f, 0.9f)` reserves the left quarter and top tenth. This area is intersected with the safe area when chips refresh.

`IsOpen` follows the sheet immediately. `Opened` begins a hold: cancel existing drags, pinch gestures and pointer captures there. On dismissal the menu waits for every finger of a toggle gesture to lift, then waits two more frames before `Closed`, even at zero time scale. Reopening keeps the hold. App pause or focus loss cancels row gestures and preserves the open sheet, focused field and hold. If the sheet is already closing, either interruption ends the hold immediately. Disposal always releases it. The game decides what to pause and which inputs stay available. Set `FocusedElement` to return the current game focus for restoration after the hold.

For code polling raw input, call `ContainsScreenPoint` with screen pixels measured from the bottom left. Remember where a press began. Ignore a sheet press until it ends, even if it leaves the sheet. Cancel a game stroke if it enters the sheet or triggers a toggle, and wait for a fresh press.

## Custom controls

`CheatRow.Custom(tree, (root, markUsed) => binding)` and `Diagnostic.Panel(id, section, tree, root => binding)` clone your own UXML. Connect events once in the binder. Return an `ICheatBinding` with `Refresh()` to read the model and `Dispose()` to disconnect. Call `markUsed()` only when a custom cheat actually runs. A view can unmount on filtering, folding, tab changes, closing, registration changes or disposal.

For template replacements keep one root and the following named parts. A name can be on the root itself. Unqualified parts are `VisualElement`s. The files under `Look` show the default classes and states.

Style `.cheats-face` for the rounded surface inside a transparent 48-point `.cheats-hit` button. The face does not grow with the button, so a skin that makes `.cheats-hit` taller sets the face's `min-height` too. Button, Option and Dropdown put their text in the optional `face` label, falling back to the button itself. Keep child labels non-pickable.

- Sheet: `tabs`, `handle`, ScrollView `scroll`, Buttons `Find` and `Close`. Replace the children of those buttons to change the icons. Keep the 48-point targets. Tab, Tag, Button and Option: Button `action`. Search: TextField `search`, Button `clear`.
- Group: Button `fold`, `arrow`, Labels `caption` and `count`. Row: Label `caption`, `star-slot`, `controls`. Star: Button `star`, `icon`.
- Switch: Toggle `value`. Choice: Label `caption`, `options`. Dropdown adds Button `fold`. Inline is a container.
- Stepper: Label `caption`, IntegerField `value`, Buttons `less` and `more`. Slider: Labels `caption` and `amount`, Slider `value`, `bands`. Band is a tinted element. Label: Label `text`.
- Chip: Labels `caption` and `amount`. Reading adds `star-slot`. Graph: `graph`. Message: Buttons `fold` and `copy`, Label `trace`.

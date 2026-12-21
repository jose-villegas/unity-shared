# Localization

A game's text in many languages, from one plain-text table per language.

- **Tables.** A table is a text file: `key = value` lines, `#` comment lines, `\n` for a line break. Its header
  says which language it is:

  ```
  @code = pt-BR
  @name = Português (Brasil)
  @matches = pt-BR
  @plural = zero-one
  @inherits = pt-PT

  menu.play = JOGAR
  result.round = RODADA {round}
  ```

  `@code` and `@name` (the language's name for itself) are required. `@matches` lists the device locales it is
  picked for (its code is always among them). `@plural` names its plural rule. `@fonts` names the script fonts it
  draws in, first first. `@inherits` names a table whose keys it falls back to before the source. Adding a language
  is adding a table and listing it in the settings: no code.
- **Settings.** `ILocalizationSettings` gives the tables (the first is the source, which every other falls back to)
  and the script fonts; `LocalizationSettings` is a ScriptableObject for it (Create > Shared > Localization
  Settings).
- **Reading.** `Localizer` (`ILocalizer`) reads the current language's table: `Get(key)`, `Format(key, name,
  value...)` with up to three named values, and `Plural(key, count)`. A key a table lacks is read from the table it
  inherits, then the source, and logged once; a key no table has is written as the key and logged once as an error.
- **Named placeholders.** A template names its values (`RODADA {round}`, `{points:N0}` with a .NET format), never
  `{0}`, so a translator sees what each is and a language orders them as its grammar wants. Numbers and dates are
  written in the language's culture (`Language.Culture`): `1.234` in Spanish, `1 234` in French.
- **Plurals** by CLDR category: a counted key gives one form per category its language's rule reads
  (`key.one`, `key.few`, `key.many`, `key.other`), or one plain `key` for every count. The rules: `none` (Japanese,
  Chinese, Korean, Vietnamese, Indonesian), `one` (English, German, Spanish, ...), `zero-one` (French, Brazilian
  Portuguese), `east-slavic` (Russian, Ukrainian), `polish`.
- **Choosing.** `LanguageSelection` reads the player's kept choice (`ILanguageStore`; `PlayerPrefsLanguageStore`
  under the game's key) and lays it on the localizer at once, or Auto: the table whose `@matches` fits the device's
  locale most specifically (`DeviceLocale.Tag()`), so a Brazilian phone reads Brazilian Portuguese and a Taiwanese one
  Traditional Chinese. A locale no table fits reads the source. `Choose(language)` switches at once (null for Auto);
  `Save()` keeps it past a kill.
- **Labels.** `LocalizedText` sits on every TMP label and says where its text comes from (`LabelSource`): a key,
  which it writes when enabled and again on every language change; code, which a script writes; or verbatim, no
  words at all. A worded label shrinks to fit its box (TMP auto-size, down to 60% by default), so a long word in
  another language never spills. Labels read the localizer the game attaches to `LocalizerHost`;
  `LocalizerHost.Watch(write)` gives any other script the same "now, and on every change".
- **Script fonts.** `ScriptFontFallback` makes a dynamic TMP font from each script font in the settings and puts it
  in TMP's fallback lists, the current language's first, so Japanese kanji are drawn in the Japanese font and not the
  Chinese one. It renders a language's characters into the atlases when the language is first used and logs any its
  fonts lack. `IScriptFonts.FontOf` names a language in its own script's font, for a language list.
- **A language list.** `CarouselSnap` settles a vertical `ScrollRect` with a row across the middle once a drag lets
  go, and `Centre(row)` opens it with the current language there. `ScrollViewCarousel` does the same for a UI
  Toolkit `ScrollView` (below). Both use the sums in `CarouselMath`.
- **Checking the tables.** `StringTableAudit.Problems(set)` lists every mistake in a game's shipped tables: a key
  given twice or a line without one, an unknown plural rule, an inherited table that doesn't exist, a source key
  missing from a table, a key only a translation has, a counted key without every form its rule reads, and a
  translation whose placeholder names differ from the source's. A game's test asserts the list is empty.
- **Logging** goes through `LocalizationLog.Info`, `.Warn` and `.Error`, which the game may point at its own logger;
  by default they go to the Unity console.

TextMesh Pro doesn't shape Arabic, Hebrew, Hindi or Thai, nor lay text out right to left, so those languages need
more than a table.

## A carousel in UI Toolkit

`new ScrollViewCarousel(scroll)` makes a `ScrollView` a carousel. Create it when the view is built and dispose it
when the view goes.

- **Rows.** `SetEntries(elements)` replaces the scroll's content with the entries in grid rows
  (`carousel-row`) of equal cells (`carousel-cell`), each entry stretched across its cell. A row holds as many as
  the widest entry fits: a text element's text, padding, border and margins, or any entry's min-width and margins if
  wider. An entry built of several elements isn't measured by the text inside it: give it a min-width, or set
  `EntryWidth` for every entry. `MostColumns` caps the count. The rows regroup when the list's width changes,
  keeping the centred or focused entry across the middle, or else the row that was there. Call `Relayout()` after
  an entry's text or font changes.
- **Opening.** `Centre(entry)` puts the entry's row across the middle, or rests the list on an end for a row near
  it. Before the list is laid out, it does so once it is.
- **Moving.** Once a drag or fling slows below `settleSpeed`, the nearest row eases to the middle in
  `settleSeconds`; let go against either end, the list rests there. A tap leaves the list still. The first finger
  down drives it, followed through the button or scroll that captures it; a drag past the scroll's threshold takes the
  finger from the entry pressed, so lifting over it doesn't click it. Another finger meanwhile presses no entry and,
  though the scroll drops its drag when any finger lifts, the carousel then follows the first finger itself. A wheel tick moves the list to its next resting offset (rows near an end share the end's),
  counted from where an earlier tick is easing it. A wheel the list can't follow goes on to the scrolls around it, and
  one over a scroll inside an entry that can still move goes to that scroll. A focused entry's row comes to the middle.
- **The scroll.** The carousel puts the scroll in vertical mode, hides the scrollers, clamps touch scrolling, takes
  the vertical wheel and coasts a fling itself, as `ScrollRect` does at `decelerationRate`, so the scroll's own
  inertia is off. `Dispose()` gives each setting back. A mouse drags no `ScrollView`; on a desktop the wheel and
  focus move the list. Touch and pen are followed on screen-space panels; on a world-space panel, or with tracked
  (XR) pointers, dragging is the scroll's own.

```csharp
carousel = new ScrollViewCarousel(panel.Q<ScrollView>("languages"));
carousel.SetEntries(buttons);
carousel.Centre(chosen);
```

## Assemblies

| Assembly | Holds |
|---|---|
| `Shared.Localization` | everything above; needs TextMesh Pro, uGUI (`com.unity.ugui`) and UI Toolkit |
| `Shared.Localization.Tests` | EditMode tests |

## Wiring it in a game

```csharp
// As the game starts, before any label is enabled:
var localizer = new Localizer(LanguageSet.Load(settings));
var selection = new LanguageSelection(localizer, new PlayerPrefsLanguageStore("MyGameLanguage"), DeviceLocale.Tag());
var fonts = new ScriptFontFallback(settings, localizer);
fonts.Install();
LocalizerHost.Attach(localizer);

// As it ends (play mode in the Editor):
fonts.Dispose();
localizer.Dispose();   // detaches it from the host
```

A game's tests check its own tables:

```csharp
CollectionAssert.IsEmpty(StringTableAudit.Problems(LanguageSet.Load(settings)));
```

The serialized fields of `LocalizationSettings`, `ScriptFont`, `LocalizedText` and `CarouselSnap` are also read
under underscore-prefixed names (`_tables` for `tables`, and so on), so assets saved with that naming keep their
values once their script reference points at the package's.

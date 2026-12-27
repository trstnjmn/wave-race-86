# Menu Style — Wave Race 86

Style specification derived from the three menu screenshots supplied by the user,
kept in sync with the implemented screens (tasks 6.6–6.8). It is an **original
interpretation**, not a copy: no Nintendo/Kawasaki logos, no copied fonts, no
Wave Race 64 rider names, no traced artwork. Implementation is procedural
(uGUI + generated sprites), see `design.md` decision 10 and
`specs/menu-visual-design/spec.md`.

The screenshots were provided inline in conversation, not as files. If they are
later placed in `design/references/`, add the exact filenames to
`design/reference-index.md` §3.

## Common visual language

- **Plates:** glossy dark-teal → green vertical gradients, thin white/green double
  borders, subtle bevel/highlight on the top edge. Generated as 9-slice sprites
  (`Plate_Green`, `Plate_Preview`, `Plate_Ranking`, 6 px slice border).
- **Typography:** bold, condensed, uppercase, white with a dark outline/shadow;
  tight letter spacing. English only. Implemented with Unity's built-in
  `LegacyRuntime.ttf` and a black `Outline` effect on plain uGUI `Text`
  (no TextMeshPro, design.md decision 10).
- **Accent:** lime / yellow-green (`#B6E52A`) for the selected entry, points
  values, markers and the 1st-place rank.
- **Submenu backdrop:** mottled purple/mauve (`#6A4B7A`) texture
  (`Backdrop_Mottle` sprite).
- **Preview panels:** cyan → light-blue gradient (`#29A9E0` → `#7FD8F0`) with a
  white ground/spray effect.
- **Controller hints:** bottom-center hint text per screen; title bars on the
  styled screens. Exact implemented strings:
  - Title screen: `(A) ENTER`
  - Main menu / Difficulty / Course Select: `(A) ENTER    (B) GO BACK`
  - Watercraft Select title bar: `(A) ENTER    (B) GO BACK    LB/RB TUNING`
  - Race pause overlay: `(A) ENTER`
  All menus are fully gamepad-navigable (D-pad/left stick moves focus, A
  confirms, B goes back, LB/RB switches tabs; see `game-shell-and-flow/spec.md`).
- **Everything is generated:** the `MenuTheme` ScriptableObject (instance
  `Assets/WaveRace86/Art/UI/MenuTheme.asset`) plus `MenuSpriteFactory` produce 9
  sprites under `Assets/WaveRace86/Art/UI/Sprites/` and 5 prefabs under
  `Assets/WaveRace86/UI/` (`MenuEntry`, `TitleBar`, `TuningSlider`,
  `ThumbnailTile`, `RankingRow`); no imported fonts or UI artwork.

## Screen flow (wizard)

`Title → Main → Difficulty → Watercraft → Course → race start`. B walks back one
step (Course → Watercraft → Difficulty → Main); the main-menu index is restored
when returning. The Difficulty step is skipped for modes that do not use it.
Implemented in `MenuController` (wizard screens are plain text stacks; Watercraft
Select is the styled screen below).

## Screen 1 — Main Menu

- Live 3D background: water, sky, a jet ski at the left, a buoy or two; **not** a
  static image. The 3D scene stays visible and animating behind the UI.
- Title bar `WAVE RACE 86` (white, 44 px) top-center; hint line bottom-center.
- Centered vertical stack of **5** focusable entries (white uppercase text,
  selected entry tinted lime):
  1. `CHAMPIONSHIP`
  2. `TIME TRIALS`
  3. `STUNT MODE`
  4. `2P VS.`
  5. `OPTIONS`
- The generated `UI/MenuEntry.prefab` (green plate bar) is available for the
  stack but the implemented entries are plain text tinted on selection.

### Wizard steps — Difficulty and Course Select

- **Difficulty:** title `<MODE>  —  DIFFICULTY`; stack `NORMAL` / `HARD` /
  `EXPERT` (selected lime).
- **Course Select:** title `COURSE SELECT`; one entry per course, uppercased
  `CourseLibrary.DisplayName` (falls back to `NO COURSES FOUND`).

## Screen 2 — Watercraft Select (`WatercraftSelectScreen`)

- **Title bar:** `TitleBar` prefab — green plate `WATERCRAFT SELECT`, hint line
  `(A) ENTER    (B) GO BACK    LB/RB TUNING` (LB/RB tab hint required by the
  spec "Visible controller hints").
- **Thumbnails:** row of 4 `ThumbnailTile` plates (96×96 px, spacing 128 px)
  below center; selected tile gets the `Tile_Frame_Selected` green border and a
  small `1P` label.
- **Left panel `WATERCRAFT SETTINGS`** (anchor 0.27/0.55, 440×380 px): tab row
  `NORMAL` / `CUSTOM` (LB/RB), then three `TuningSlider` rows:
  - `HANDLING` — `LIGHT` ↔ `HEAVY`
  - `ENGINE` — `DASH` ↔ `TOP END`
  - `GRIP` — `LOOSE` ↔ `TIGHT`
  Each slider is a red → yellow → blue gradient bar (`Slider_Track`) with a
  yellow marker (`Slider_Marker`) travelling x −160..160, mapped linearly from
  the three continuous tuning axes (0..1). Under NORMAL the gauges stay visible
  but locked at the neutral 0.5 marker and dimmed (alpha 0.45); CUSTOM unlocks
  them; editing under NORMAL flips the panel to CUSTOM first.
- **Right panel:** cyan `Plate_Preview` gradient (anchor 0.73/0.55, 460×380 px)
  with a white spray strip and the rider name in white at the bottom — the
  game's own four riders (KAI / MIRA / REX / SUNNY, uppercased). 2D preview by
  design; the live 3D requirement is met by the Menu scene behind the overlay.
- Backdrop: mottled purple (`Backdrop_Mottle`).

## Screen 3 — Circuit Ranking (`CircuitRankingScreen`)

- Black dimmer at 0.55 alpha over the race scene; centered `Plate_Ranking`
  plate 720×560 px (teal gradient, white/green border, subtle bevel).
- Header: `CIRCUIT RANKING` in bold white uppercase.
- **4 rows** (`RankingRow` prefab): rank number (1st in lime), rider name in
  bold white, and `POINTS n` in small lime text (size 16).
- Row separators: `Separator_Line` sprites 600×2 px, subtle dark-teal.
- Bottom line: `POINTS NEEDED TO ADVANCE  n` with the number in lime
  (`Scoring.PointsRequired`).

## Pause overlay (race scene)

- Black dimmer at 0.65 alpha; `PAUSED` title (48 px white) and hint `(A) ENTER`.
- Four entries: `CONTINUE`, `RETIRE`, `START FROM BEGINNING`, `QUIT THE GAME`
  (selected entry lime).

## Palette (for `MenuTheme.asset`)

Exact fields of `Assets/WaveRace86/Scripts/UI/MenuTheme.cs`; the generated
instance is `Assets/WaveRace86/Art/UI/MenuTheme.asset`.

| Token | Color | Use |
|---|---|---|
| `PlateDark` | `#0E3B4A` | plate gradient bottom, borders shadow |
| `PlateGreenTop` | `#1E7A4B` | main menu / title bar gradient top |
| `PlateGreenBottom` | `#0E3B2E` | main menu / title bar gradient bottom |
| `AccentLime` | `#B6E52A` | selection, points values, slider markers, 1st rank |
| `BorderWhite` | `#E8FFFF` | thin borders, labels |
| `RankingTealTop` | `#0B6E7A` | ranking plate gradient top |
| `RankingTealBottom` | `#0E4B5A` | ranking plate gradient bottom |
| `BackdropPurple` | `#6A4B7A` | mottled submenu backdrop |
| `PreviewCyanTop` | `#29A9E0` | rider preview gradient top |
| `PreviewCyanBottom` | `#7FD8F0` | rider preview gradient bottom |
| `SliderRed` | `#D23B3B` | slider gradient start (LIGHT / LOOSE / DASH side) |
| `SliderYellow` | `#E8C22A` | slider gradient middle |
| `SliderBlue` | `#3B4FD2` | slider gradient end (HEAVY / TIGHT / TOP END side) |
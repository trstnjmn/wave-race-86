# Autonomous Run Report — Wave Race 86

**Status: completed.** All selected task groups (1–7) ran to completion; every task
finished `done` and every group passed its gate. No hard blockers, no early stop
(`stoppedAt: null`). `main` was untouched throughout; each group lives on its own
`feature/wr86-g*` branch awaiting review/merge in OpenChamber.

| Group | Branch | Gate verdict | Rounds |
|---|---|---|---|
| 1 — Unity bootstrap and foundation | `feature/wr86-g1-unity-bootstrap` | pass | 0 |
| 2 — Pure race rules and headless tests | `feature/wr86-g2-race-rules` | pass | 0 |
| 3 — LowPoly Water and watercraft control | `feature/wr86-g3-water-control` | pass | 0 |
| 4 — Courses, wave conditions and AI | `feature/wr86-g4-courses-ai` | **fail → pass** | 0 → 1 |
| 5 — Jetskis, riders and low-poly art | `feature/wr86-g5-art` | pass | 0 |
| 6 — Shell, HUD, modes, audio and persistence | `feature/wr86-g6-shell-hud` | pass | 0 |
| 7 — Linux build, AppImage and final verification | `feature/wr86-g7-build-appimage` | pass | 0 |

Group 4's round-0 gate **failed** on one material spec gap (CRITICAL: every shipped
course asset had zero land polygons because `CourseDefinition.LandPolygons` was
declared `List<List<Vector2>>`, a shape Unity 6000.3.31f1 silently does not
serialize). Fixed by task `g4-fix-r1` (commit `9d47d7e`: `[Serializable]`
`LandPolygon` wrapper, all 9 assets regenerated, land checks hardened); round-1
gate passed. No other gate failure occurred.

## Group 1 — Unity bootstrap and foundation (gate: pass, round 0)

All five tasks done on first attempt; headless self-test green each time
(`WaveRace86SelfTest: 0 failures (version 0.1.0+1)`, exit 0, 0 compile errors).

| Task | Status | Commit | Summary | Verification |
|---|---|---|---|---|
| 1.1 | done | `9cbcf5e` | Bootstrapped Unity 6000.3.31f1 project via `unity projects create` (3d/bare/no-cloud), copied Assets/Packages/ProjectSettings into repo root; no OpenSpec/design files touched. | `unity projects create` exit 0; `ProjectVersion.txt` = 6000.3.31f1; batch-mode run exit 0, no `error CS`; tree clean after commit. Note: CLI reported ENGINE_UPDATE_AVAILABLE (6000.7.1f1), not acted on — spec pins 6000.3.31f1. |
| 1.2 | done | `4b4d722` | Installed com.unity.pipeline 1.2.0 and com.unity.cinemachine 3.1.8 via `unity pipeline install` / `unity command package add`; inputsystem 1.20.2 and test-framework 1.6.0 already present; manifest never hand-edited. | Batch-mode compile run exit 0, no `error CS`; manifest read back with all four packages. |
| 1.3 | done | `7b6e59d` | Created `Assets/WaveRace86/` folder tree per design.md §2, `Constants.cs` (3 laps, power 5, misses 5, course-out 5, 18/26 m/s, points 7/4/2/1/0) and `WaveRace86SelfTest.cs`. WR64 research pass logged; manual-vs-spec start-position conflict flagged for task 2.4. | Self-test run exit 0, "0 failures (version 0.1.0+1)"; tree clean. |
| 1.4 | done | `223c165` | `GameFlow.cs` (Boot/Menu/Race), `IPlatformServices` + `DesktopPlatformServices`; all Unity platform APIs confined to `Scripts/Platform/`. | Self-test 0 failures; platform-API leak grep outside `Scripts/Platform/` → no matches. |
| 1.5 | done | `cea979f` | Input actions asset (8 actions, gamepad+keyboard+touch), `IInputSource`/`InputSystemSource`, `MenuNav` with deadzone quantization fix (Unity `Mathf.Sign(0)` returns 1). No Throttle action (auto-acceleration design). | Compile run + self-test both exit 0, 0 failures; pushed; tree clean. |

Blockers: none.

## Group 2 — Pure race rules and headless tests (gate: pass, round 0)

| Task | Status | Commit | Summary | Verification |
|---|---|---|---|---|
| 2.1 | done | `20b461f` | Pure `RaceState.cs`: buoy passes (red left / yellow right per manual p.5 — spec's contradictory "Wrong yellow pass" scenario resolved in favour of the manual and logged), power/miss DQ, laps, 5-count Course Out, finish order + points. Branch based on g1 (not yet merged to main). | Self-test exit 0, 0 failures. |
| 2.2 | done | `d849526` | `Scoring.cs`: difficulty enums, advancement tables Normal (1,2,4,8,12,16) / Hard (2,4,6,10,14,21,28) / Expert (2,4,8,12,16,23,30,37), gate-order tie-break. | Self-test exit 0, 0 failures. |
| 2.3 | done | `7fc5188` | Thin trigger adapters `BuoyPassage`, `LapTracker`, `CourseOutTracker`; added "Watercraft" tag; synthetic-event self-tests. | Self-test exit 0, 0 failures; license Unity Personal. |
| 2.4 | done | `0a88636` | `RaceManager.cs` MonoBehaviour driver: per-racer RaceState, previous-finish-order grid (player on pole per spec — manual's "player starts last" conflict resolved spec-wins, logged), 3-2-1-GO countdown, finish/retire resolution. | Attempt 1 failed 1 check (float countdown epsilon); fixed with `CountdownEpsilon` (documented retry 1 of 3); attempt 2 exit 0, 0 failures. |

Blockers: none.

## Group 3 — LowPoly Water and watercraft control (gate: pass, round 0)

| Task | Status | Commit | Summary | Verification |
|---|---|---|---|---|
| 3.1 | done | `cf82750` | Imported only the four allowed LowPoly Water files (GUID-preserving `.meta` copies), runtime 201×201-vertex low-poly water mesh, `WaveSettings` ScriptableObject (defaults 0.5 m / 0.5 Hz / 15 m). | Batch run exit 0, no shader/compile errors; self-test 0 failures. |
| 3.2 | done | `252da9f` | `WaterHeight.Sample(x, z, time)` CPU sampler mirroring the mesh formula operation-for-operation on the shared WaveSettings. | Self-test exit 0; CPU height == deformed mesh vertex height within 0.05 m across all 40,401 vertices × 3 times × 6 presets. Documented batch-mode frozen-MeshFilter-snapshot finding. |
| 3.3 | done | `0e69892` | `JetskiController`: auto-acceleration to 18 m/s, yaw cap 90°/s with Handling/Grip scaling, 18→26 m/s power band, wave pitch/roll/bob coupling, airborne/landing transitions. | Attempt 1 failed on CS1501 (`Mathf.Approximately` 3-arg); fixed, attempt 2 exit 0, 0 failures. |
| 3.4 | done | `3709bde` | `RiderDefinition` (4 riders, five 1–5 ratings), `TuningPreset` (NORMAL/CUSTOM, per-watercraft persistence via `SaveServiceStub` seam), controller wiring. | 3 attempts (max allowed): runs 1–2 failed from a test bug (stacked controllers sharing a transform); fixed; run 3 exit 0, 0 failures. |

Blockers: none.

## Group 4 — Courses, wave conditions and AI (gate: **fail round 0 → pass round 1**)

Round-0 failure (verbatim finding): *"CRITICAL — All 9 course assets ship with zero
land polygons. Root cause: CourseDefinition.cs declares `public List<List<Vector2>>
LandPolygons`, and Unity 6000.3.31f1 silently skips nested-generic-list fields during
YAML serialization… the validator's land checks and the self-test's mirror-land
comparison are vacuous against the shipped data, and the spec's dolphin-park
'islands and piers' requirement is unmet by the data."* Fixed by `g4-fix-r1`
(`9d47d7e`, wrapper type + regeneration + hardened land gate); round-1 gate passed
with all 64 orientation×difficulty variant checks and 4 open-area checks valid.

| Task | Status | Commit | Summary | Verification |
|---|---|---|---|---|
| 4.1 | done | `1ec1ebd` | Course data layer: `CourseDefinition`, `CourseLibrary` (Normal 6 / Hard 7 / Expert 8 circuits + dolphin-park), authoring of 9 assets, `CourseValidator` acceptance gate. Two authoring fixes during verification (buoy sampler, frost-coast geometry). | `CourseValidator.Run` exit 0: "all 9 courses valid". |
| 4.2 | done | `d46eef6` | Validator: buoy passage-lane check, closed simple-boundary check; 4 rejection fixtures in self-test. | Validator + self-test exit 0, 0 failures. |
| 4.3 | done | `8c3e758` | `WaveConditions` (Calm 0.25/0.35, Normal 0.5/0.5, Wild 0.9/0.75; ranked only on default), per-course prop sets, unique-identity validation. | Authoring + validator + self-test all exit 0; `openspec validate --strict` valid. |
| 4.4 | done | `67e0174` | `AiRacer`/`WaypointFollower`: 3 bots, correct-side buoy aiming, difficulty speeds 20/23/26 m/s, stability-scaled collisions, fair rubberband (≤ +2 m/s, hard-capped 26). | Attempt 1 failed 2 checks (float rounding at course line); fixed with 0.5 m crossing epsilon; attempt 2 exit 0, 0 failures. |
| 4.5 | done | `6427354` | `CourseVariant` (Standard/Mirrored/Reversed/MirroredReversed) with transformed deep copies, gate anchoring, Red/Yellow swap, record reset; 36 variants pass validator. | Self-test exit 0, 0 failures. |
| 4.6 | done | `736b5e1` | `DifficultyVariant`: Hard lines (7 m perpendicular shift), extra obstacle clusters, re-sampled Hard buoys, 1.1× AI speed; all 8 Hard variants validated. | Authoring + self-test exit 0, 0 failures. |
| 4.7 | done | `dd8012f` | Validator extension: 4 orientations × 2 difficulties × 8 courses = 64 checks + 4 dolphin-park checks. Note: the run prompt described 4.7 as "Implement DifficultyVariant", but the binding tasks.md line is the validator extension (DifficultyVariant was 4.6); mismatch logged in assumptions-log. | `CourseValidator.Run` exit 0: all 64 + 4 valid; self-test regression 0 failures. |
| g4-fix-r1 | done | `9d47d7e` | Gate fix: `LandPolygons` re-shaped to `[Serializable]` wrapper list (round-trip verified), all 9 assets regenerated (purely additive diff), land checks hardened in validator + self-test. | Regenerate + self-test + validator all exit 0; 32 land polygons across 9 assets; tree clean. |

Blockers: none (round-0 gate finding resolved by g4-fix-r1).

## Group 5 — Jetskis, riders and low-poly art (gate: pass, round 0)

| Task | Status | Commit | Summary | Verification |
|---|---|---|---|---|
| 5.1 | done | `2904876` | `MeshGenerator.cs`: 4 faceted jetski hulls + 4 rider bodies as vertex-colored meshes. | Attempts 1–2 failed on compile errors (CS1061, CS0029); attempt 3 exit 0, "wrote 8 meshes". |
| 5.2 | done | `b83fbd4` | 10 course-prop meshes (R/L/pink buoys, checkered gate, island, ramp, 4 obstacles) — 18 total. | `MeshGenerator.Build` exit 0, "wrote 18 meshes"; validator still green. |
| 5.3 | done | `98b1291` | Selective import of individual asset-library files (rocks, fish, beach props, Farland Skies sky PNGs) with original `.meta`; no pack scripts, no whole packs. | Batch import run exit 0, 101 imports, 0 failures; no Farland scripts under Assets/. |
| 5.4 | done | `cf203bc` | `design/art-bible.md`: palette, mesh pipeline, hull/rider/prop derivations, reference-image mapping. Documentation-only task (no Unity acceptance command). | File exists; all 18 meshes have `.meta`; only the 5.4 checkbox changed. |

Blockers: none. Non-blocking observation from gate: art-bible.md §7 says "4 rock
DAEs" but 24 were imported (6 types × 4 variants) — doc count inaccuracy only.

## Group 6 — Shell, HUD, modes, audio and persistence (gate: pass, round 0)

| Task | Status | Commit | Summary | Verification |
|---|---|---|---|---|
| 6.1 | done | `b019d65` | `SceneBuilder` (idempotent Boot/Menu/Race generation, build settings, self-verify) + `MenuController` (title→main→difficulty→watercraft→course flow, WR64 pause menu). | `SceneBuilder.BuildAll` exit 0 incl. idempotency re-run; self-test regression 0 failures. |
| 6.2 | done | `1ae300b` | `RaceHUD`: lap-time/speed/order/miss/power/guide-arrow formatting + uGUI overlay. | Run 1 failed 2 FormatGateGap checks (de-DE culture); fixed with InvariantCulture; run 2 exit 0, 0 failures. |
| 6.3 | done | `a380033` | `AudioManager` (crossfade, engine loop, SFX pool), `MusicZoneController`, `SfxLibrary` procedural fallback; 8 MP3s copied in. | BuildAll + self-test (~60 audio checks) exit 0. |
| 6.4 | done | `25a8a92` | Persistence (`SaveService`, options, records keyed by course/variant), `OptionsMenu`, `ChampionshipCircuit`, `TimeTrial`, `TwoPlayerVs` (split screen, 1.05× handicap). | Attempt 1 failed 1 check (eliminated circuit offered next course); fixed; attempt 2 exit 0, 0 failures. |
| 6.5 | done | `1e682df` | Stunt Mode loop: `StuntRun` (time score, ring chains, move points, repeat penalty, ramp gate), checkpoint/ring triggers, `TrickDetector`. | Attempt 1 failed 2 checks (test arithmetic + flip classification); fixed; re-run exit 0, 0 failures. |
| 6.6 | done | `70c8c12` | `MenuTheme` + `MenuSpriteFactory`: 9-slice sprites and 5 UI prefabs. | Run 1 failed on NPOT marker resize; fixed (forced `TextureImporterNPOTScale.None`); run 2 exit 0. |
| 6.7 | done | `058cf77` | Styled Watercraft Select (thumbnails, NORMAL/CUSTOM tuning sliders) and Circuit Ranking screens wired into MenuController. | 2 fix rounds (within 3-retry limit): BuildAll + self-test both exit 0. |
| 6.8 | done | `f0770a2` | Synced `design/menu-style.md` with the implemented menus (docs-only). | Docs-only diff committed; no new `.meta` files needed (verified). |
| 6.9 | done | `1032188` | Course orientation option (7th menu entry), per-(courseId, variant) records, Expert circuit always Reversed. | Self-test exit 0, 0 failures; `openspec validate --strict` valid. |

Blockers: none.

## Group 7 — Linux build, AppImage and final verification (gate: pass, round 0)

| Task | Status | Commit | Summary | Verification |
|---|---|---|---|---|
| 7.1 | done (attempt 2) | `dc9d295` | `LinuxBuild.cs` `BuildLinux()`: scene check, product settings, `BuildPipeline.BuildPlayer` for StandaloneLinux64, output verification. Attempt 1 ended in status `continue` (build retry in progress, no commit); attempt 2 completed it, including moving the stale failed-attempt-1 build log out of `Logs/`. | `unity build . --target StandaloneLinux64` exit 0, "Exiting batchmode successfully"; `WaveRace86.x86_64` (ELF) + `WaveRace86_Data/` exist; tree clean, local == origin. |
| 7.2 | done | `15898f7` | `tools/build-appimage.sh` + `tools/smoke-test-appimage.sh`; title-screen readiness marker added to `MenuController.Start` and player rebuilt. | Build exit 0; AppImage produced (64M, executable); smoke test exit 0 ("reached the title screen… log clean"); failure paths behave as documented; self-test 0 failures. |
| 7.3 | done | `bff25a7` | Full verification sweep + README build/AppImage section. | Self-test 0 failures; `openspec validate --strict` valid; all four README commands run as written and pass. |
| 7.4 | done | `c920a7a` | Final commit "Wave Race 86: Linux MVP"; 7.4 checkbox ticked. | 275 on-disk `.meta` == 275 tracked; no Library/Temp/Logs/Builds in git; tree clean; HEAD == origin. |

Blockers: none. The change is ready for `/openspec-archive-change` after user acceptance.

## Morning checklist (run completed)

From `design/autonomous-run.md`:

```bash
cat AUTONOMOUS_REPORT.md
cat design/assumptions-log.md
cat design/research-log.md
git branch -a
openspec status --change build-wave-race-86
git status --short
ls -lh Builds/WaveRace86-x86_64.AppImage
```

Then review/merge the `feature/wr86-g*` branches in OpenChamber and decide about
`/openspec-archive-change`.

Notes for the morning:

- Groups 1–5 are **not merged to main**; later branches were stacked on the
  previous group's branch as permitted by AGENTS.md (g2←g1, g3←g2, g4←g3,
  g5←g4, g6←g5, g7←g6). Merge order must follow that chain.
- Every assumption and research entry is logged in `design/assumptions-log.md`
  and `design/research-log.md` (incl. spec-vs-manual conflicts: buoy pass sides,
  player start position, "Wrong yellow pass" scenario).
- Known non-blocking items: Unity 6000.7.1f1 update available (not applied —
  spec pins 6000.3.31f1); art-bible rock-count typo; template scaffolding left
  directly under `Assets/` from the 1.1 bootstrap.
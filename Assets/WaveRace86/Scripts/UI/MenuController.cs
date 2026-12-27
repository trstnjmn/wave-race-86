using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WaveRace86;

// Wave Race 86 — menu shell and race pause controller (OpenSpec task 6.1).
//
// Binding from openspec/changes/build-wave-race-86/specs/game-shell-and-flow/
// spec.md: "Title screen and main menu" (boot to a title screen, A shows the
// five-entry main menu), "Full gamepad menu navigation" (D-pad/stick moves
// focus, A accepts, B goes back, LB/RB switches tabs), "Menu hierarchy"
// (Title → Main Menu → Mode Setup → Race with watercraft/course selection),
// "Pause menu" (Start offers Continue, Retire, Start From Beginning, Quit The
// Game — the exact WR64 entries, research-log 6.1) and "Scene flow and state
// cleanup" (Boot → Menu → Race; returning to the menu abandons the circuit).
// design.md Decision 10 keeps the menus plain uGUI (UnityEngine.UI.Text, no
// TMP); the styled plates/sliders/thumbnails of design/menu-style.md arrive
// with tasks 6.6/6.7 (MenuTheme, MenuSpriteFactory, visual screens) — this
// controller owns the flow and focus, not the final look.
//
// One class serves all three scenes through the serialized `Role` field that
// Editor/SceneBuilder.cs assigns (design/assumptions-log.md task 6.1):
//   Title    (Boot.unity)  — title screen; A/Start loads the Menu scene.
//   MainMenu (Menu.unity)  — Main Menu → Mode Setup wizard → Race.
//   RacePause(Race.unity)  — sets up the race from RaceSelection and owns the
//                            Start-button pause menu.
// Navigation focus lives in MenuNav (selection index, edge-triggered repeats);
// button presses are edge-detected here so a held A never skips wizard steps.
// LB/RB switch the NORMAL/CUSTOM tuning tabs on the styled Watercraft Select
// screen (task 6.7; game-shell spec "Switch tabs").

/// <summary>Which screen family a <see cref="MenuController"/> instance drives.</summary>
public enum MenuRole
{
    /// <summary>Boot.unity: the title screen shown at launch.</summary>
    Title,

    /// <summary>Menu.unity: Main Menu → Mode Setup → start race.</summary>
    MainMenu,

    /// <summary>Race.unity: race setup + the Start-button pause menu.</summary>
    RacePause,
}

/// <summary>The five main-menu game modes (menu-style.md Screen 1; WR64's
/// three single-player modes plus the multiplayer entry, research-log 6.1).</summary>
public enum GameMode
{
    Championship,
    TimeTrials,
    StuntMode,
    TwoPlayerVs,
    Options,
}

/// <summary>
/// One-shot carrier for the mode-setup selections: <see cref="MenuController"/>
/// (MainMenu role) fills it in before <see cref="GameFlow.LoadRace"/> and the
/// Race scene's controller reads it to apply rider + race setup. Static because
/// the selection crosses a scene boundary and no save state exists yet (the
/// real SaveService of task 6.4 persists records/tuning, not in-flight setup).
/// </summary>
public static class RaceSelection
{
    /// <summary>Mode confirmed on the main menu.</summary>
    public static GameMode Mode = GameMode.Championship;

    /// <summary>Difficulty confirmed in the wizard (championship/time trials/2P).</summary>
    public static RaceDifficulty Difficulty = RaceDifficulty.Normal;

    /// <summary>Selected watercraft/rider id (1-based, <see cref="RiderDefinition"/>).</summary>
    public static int RiderId = 1;

    /// <summary>Selected course slug id (see <see cref="CourseLibrary"/>).</summary>
    public static string CourseId = "coral-bay";

    /// <summary>
    /// Tuning confirmed on Watercraft Select (task 6.7): the NORMAL preset or
    /// the player's CUSTOM axes; applied to the jetski by the Race scene's
    /// MenuController (JetskiController.ApplyTuning) and persisted per
    /// watercraft through TuningStore when a save service exists.
    /// </summary>
    public static TuningPreset Tuning = TuningPreset.Normal;
}

/// <summary>
/// Drives one menu screen family from an <see cref="IInputSource"/>: the title
/// screen, the Main Menu → Mode Setup → Race flow, and the race pause menu.
/// Builds its uGUI in code (SceneBuilder only places the canvas + this
/// component), keeps focus in <see cref="MenuNav"/> and restores the previous
/// selection when B steps back (spec "Navigate backwards").
/// </summary>
public class MenuController : MonoBehaviour
{
    // Accent/foreground colors from design/menu-style.md "Palette" (the full
    // MenuTheme ScriptableObject arrives with task 6.6).
    private static readonly Color AccentLime = new Color(0.714f, 0.898f, 0.165f); // #B6E52A
    private static readonly Color TextWhite = new Color(0.910f, 1.000f, 1.000f);  // #E8FFFF
    private static readonly Color DimWhite = new Color(0.750f, 0.800f, 0.800f);

    [Tooltip("Which screens this instance drives; assigned by Editor/SceneBuilder.")]
    public MenuRole Role = MenuRole.MainMenu;

    [Tooltip("WaveRace86Input action map asset (Settings/); assigned by SceneBuilder.")]
    public InputActionAsset InputAsset;

    // --- Task 6.7 menu assets (all optional; SceneBuilder wires them from the
    // 6.6 MenuSpriteFactory output — Assets/WaveRace86/UI/ prefabs and
    // Art/UI/Sprites/ sprites). Every screen element has a code fallback, so
    // the menus still build (plain text/tiles) when a reference is missing.
    [Tooltip("Palette ScriptableObject (Art/UI/MenuTheme.asset).")]
    public MenuTheme Theme;

    [Tooltip("Green entry bar prefab (UI/MenuEntry.prefab) — main menu stack.")]
    public GameObject MenuEntryPrefab;

    [Tooltip("Green title plate prefab (UI/TitleBar.prefab).")]
    public GameObject TitleBarPrefab;

    [Tooltip("Tuning gauge row prefab (UI/TuningSlider.prefab).")]
    public GameObject TuningSliderPrefab;

    [Tooltip("Watercraft thumbnail prefab (UI/ThumbnailTile.prefab).")]
    public GameObject ThumbnailTilePrefab;

    [Tooltip("Circuit ranking row prefab (UI/RankingRow.prefab).")]
    public GameObject RankingRowPrefab;

    [Tooltip("Mottled purple submenu backdrop (Art/UI/Sprites/Backdrop_Mottle).")]
    public Sprite BackdropSprite;

    [Tooltip("Cyan rider-preview plate (Art/UI/Sprites/Plate_Preview).")]
    public Sprite PreviewPlateSprite;

    [Tooltip("Teal ranking plate (Art/UI/Sprites/Plate_Ranking).")]
    public Sprite PlateRankingSprite;

    [Tooltip("Dark-teal row separator (Art/UI/Sprites/Separator_Line).")]
    public Sprite SeparatorSprite;

    [Tooltip("Slider gradient bar (Art/UI/Sprites/Slider_Track).")]
    public Sprite SliderTrackSprite;

    [Tooltip("Yellow slider marker (Art/UI/Sprites/Slider_Marker).")]
    public Sprite SliderMarkerSprite;

    private MenuNav m_nav;
    private InputSystemSource m_source;
    private RectTransform m_screenRoot; // rebuilt on every screen change
    private readonly List<Text> m_entryTexts = new List<Text>();

    // MainMenu-role wizard state.
    private enum MenuScreen { Main, Difficulty, Watercraft, Course }

    private MenuScreen m_screen = MenuScreen.Main;
    private GameMode m_mode = GameMode.Championship;
    private RaceDifficulty m_difficulty = RaceDifficulty.Normal;
    private int m_savedMainIndex;
    private int m_savedDifficultyIndex;
    private int m_savedWatercraftIndex;
    private IReadOnlyList<string> m_courseIds = System.Array.Empty<string>();

    // Task 6.7: styled screens built on demand under m_screenRoot. The
    // watercraft screen lives while the wizard is on MenuScreen.Watercraft;
    // the ranking screen appears once after a Championship race ends
    // (RaceManager.RaceEnded) and swallows Submit back to the menu.
    private WatercraftSelectScreen m_watercraftScreen;
    private CircuitRankingScreen m_rankingScreen;
    private ChampionshipCircuit m_championshipCircuit;
    private bool m_rankingShown;

    /// <summary>Gauge sweep rate under CUSTOM (full 0..1 travel ≈ 1.25 s).</summary>
    private const float TuningAdjustRatePerSecond = 0.8f;

    // RacePause-role state.
    private RaceManager m_raceManager;
    private CourseOutTracker m_courseOut;
    private JetskiController m_jetski;
    private GameObject m_pauseOverlay;
    private bool m_racePaused;
    private int[] m_roster = { 1, 2, 3, 4 };

    // Task 6.4 wiring: the options overlay (MainMenu role) and the time-trial
    // pause menu that replaces the generic 4-entry pause menu (RacePause role).
    private OptionsMenu m_optionsMenu;
    private bool m_timeTrialMode;
    private TimeTrialPauseMenu m_timeTrialPause;

    // Button edge detectors (IInputSource buttons read as held state).
    private bool m_prevSubmit;
    private bool m_prevCancel;
    private bool m_prevPause;
    private bool m_prevNextTab; // task 6.7: NORMAL/CUSTOM tab switching
    private bool m_prevPrevTab;

    private static Font s_font;

    private void Awake()
    {
        m_nav = GetComponent<MenuNav>() ?? gameObject.AddComponent<MenuNav>();

        if (InputAsset == null)
        {
            Debug.LogError(
                "MenuController: no InputActionAsset assigned (SceneBuilder wires " +
                "Settings/WaveRace86Input.inputactions); menus disabled.");
            enabled = false;
            return;
        }

        m_source = new InputSystemSource(InputAsset);
        m_nav.SetSource(m_source);
        m_nav.SelectionChanged += OnSelectionChanged;

        BuildScreen();

        // Time Trials get their own 5-choice pause menu (game-modes spec
        // "Time Trials"); the generic 4-entry pause menu stays out of the way
        // for the whole run (design/assumptions-log.md task 6.4).
        m_timeTrialMode = Role == MenuRole.RacePause
            && RaceSelection.Mode == GameMode.TimeTrials;

        if (Role == MenuRole.RacePause && !m_timeTrialMode)
        {
            BuildPauseOverlay();
        }
    }

    private void OnEnable()
    {
        m_source?.Enable();
    }

    private void OnDisable()
    {
        m_source?.Disable();
    }

    private void Start()
    {
        // Task 6.3: title and main menu share the title/menu track (design/
        // reference-index.md §6 "Global tracks": 01_title_wave_racer.mp3 →
        // title/menu). Options (task 6.4) and victory (task 6.7) trigger their
        // own tracks when those screens arrive; race BGM is driven by
        // MusicZoneController in the Race scene.
        if (Role != MenuRole.RacePause)
        {
            AudioManager.Instance?.PlayMusic(AudioManager.TitleTrackId);
        }

        // Task 7.2 / specs/build-and-release "AppImage smoke test": the packaged
        // player logs this readiness marker once the title screen is up;
        // tools/smoke-test-appimage.sh greps the player log for it as evidence
        // that the AppImage launched and reached the title screen.
        if (Role == MenuRole.Title)
        {
            Debug.Log("WaveRace86: title screen ready");
        }

        if (Role == MenuRole.RacePause)
        {
            SetupRaceFromSelection();

            // Task 6.7: a Championship race carries a real circuit — when it
            // ends, its finish order is submitted and the Circuit Ranking
            // screen shows the standings + advancement threshold (spec
            // "Show rankings"). Scene-local only; returning to the menu
            // abandons it (assumptions-log 6.7 fix 4).
            if (RaceSelection.Mode == GameMode.Championship && m_raceManager != null)
            {
                OptionsStore options = null;
                try
                {
                    options = new OptionsStore(GameSave.Instance);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("MenuController: no save service (" + e.Message +
                        "); circuit unlocks disabled.");
                }
                m_championshipCircuit = new ChampionshipCircuit(
                    RaceSelection.Difficulty, RaceSelection.RiderId, options);
                // Task 6.9: an Expert circuit runs all 8 courses in the
                // Reversed orientation (m_championshipCircuit.Variant /
                // ChampionshipCircuit.VariantFor) — the options orientation
                // applies to Time Trials / 2P VS only. Course instantiation
                // consumes the circuit's Variant when it lands.
                m_raceManager.RaceEnded += OnChampionshipRaceEnded;
            }

            if (m_timeTrialMode)
            {
                // 5-choice pause menu + clock/record driver (task 6.4).
                Canvas canvas = GetComponentInParent<Canvas>();
                GameObject pauseGo = new GameObject("TimeTrialPauseMenu");
                if (canvas != null)
                {
                    pauseGo.transform.SetParent(canvas.transform, false);
                }
                m_timeTrialPause = pauseGo.AddComponent<TimeTrialPauseMenu>();
                m_timeTrialPause.Initialize(InputAsset);

                GameObject runnerGo = new GameObject("TimeTrialRunner");
                TimeTrialRunner runner = runnerGo.AddComponent<TimeTrialRunner>();
                runner.CourseId = RaceSelection.CourseId;
            }
            else if (RaceSelection.Mode == GameMode.TwoPlayerVs)
            {
                // Split screen, alternate colors, handicap (task 6.4).
                GameObject twoPGo = new GameObject("TwoPlayerSetup");
                twoPGo.transform.SetParent(transform, false);
                twoPGo.AddComponent<TwoPlayerRaceSetup>();
            }
        }
    }

    private void Update()
    {
        if (m_source == null)
        {
            return;
        }

        bool submit = Pressed(m_source.Submit, ref m_prevSubmit);
        bool cancel = Pressed(m_source.Cancel, ref m_prevCancel);
        bool pause = Pressed(m_source.Pause, ref m_prevPause);
        // Task 6.7: LB/RB switch tabs on the tabbed Watercraft Select screen
        // (game-shell spec "Switch tabs"); MenuNav still raises its own tab
        // events so the wiring stays testable headlessly.
        bool nextTab = Pressed(m_source.NextTab, ref m_prevNextTab);
        bool prevTab = Pressed(m_source.PrevTab, ref m_prevPrevTab);

        switch (Role)
        {
            case MenuRole.Title:
                // Spec: "on Start or A, show a main menu" — the main menu is the
                // Menu scene (GameFlow.BootSceneName is the title-screen scene).
                if (submit || pause)
                {
                    GameFlow.LoadMenu();
                }
                break;

            case MenuRole.MainMenu:
                // While the options overlay (task 6.4) is open it owns the
                // input; the main menu underneath stays frozen.
                if (m_optionsMenu != null && m_optionsMenu.IsOpen)
                {
                    break;
                }
                if (m_screen == MenuScreen.Watercraft && m_watercraftScreen != null)
                {
                    // Task 6.7: LB/RB switch the NORMAL/CUSTOM tuning tabs;
                    // the new tab's first selectable entry takes focus
                    // (game-shell spec "Switch tabs").
                    if (nextTab || prevTab)
                    {
                        SetTuningTab(!m_watercraftScreen.IsCustom);
                    }
                    // CUSTOM: up/down sweeps the focused gauge row (the
                    // horizontal axis stays with tile/slider focus in MenuNav).
                    if (m_watercraftScreen.IsCustom)
                    {
                        float vy = m_source.Navigate.y;
                        if (Mathf.Abs(vy) > 0.01f)
                        {
                            m_watercraftScreen.AdjustFocusedSlider(
                                vy * TuningAdjustRatePerSecond * Time.deltaTime);
                        }
                    }
                }
                if (submit)
                {
                    OnMenuSubmit();
                }
                if (cancel)
                {
                    OnMenuBack();
                }
                break;

            case MenuRole.RacePause:
                if (m_rankingShown)
                {
                    // The circuit ranking covers the frozen race; A returns to
                    // the menu (multi-round circuit progression across scene
                    // loads is out of 6.7 scope — assumptions-log 6.7 fix 4).
                    if (submit)
                    {
                        GameFlow.LoadMenu();
                    }
                    break;
                }
                if (m_timeTrialMode)
                {
                    break; // TimeTrialPauseMenu owns Start while a trial runs
                }
                if (pause)
                {
                    TogglePause();
                }
                if (m_racePaused && submit)
                {
                    ActivatePauseEntry(m_nav.SelectedIndex);
                }
                break;
        }
    }

    // --- MainMenu role: Title → Main Menu → Mode Setup → Race ----------------

    private void OnMenuSubmit()
    {
        switch (m_screen)
        {
            case MenuScreen.Main:
                m_mode = MainModes()[m_nav.SelectedIndex];
                m_savedMainIndex = m_nav.SelectedIndex;
                if (m_mode == GameMode.Options)
                {
                    // Task 6.4: the six-entry options screen (game-shell spec
                    // "Options screen") opens as an overlay over the main menu.
                    OpenOptionsMenu();
                    break;
                }
                // Stunt Mode has no difficulty step (WR64 stunt runs are single
                // open areas); every other mode picks a difficulty first.
                ShowScreen(m_mode == GameMode.StuntMode
                    ? MenuScreen.Watercraft
                    : MenuScreen.Difficulty);
                break;

            case MenuScreen.Difficulty:
                m_difficulty = Difficulties()[m_nav.SelectedIndex];
                m_savedDifficultyIndex = m_nav.SelectedIndex;
                ShowScreen(MenuScreen.Watercraft);
                break;

            case MenuScreen.Watercraft:
                // Task 6.7: the highlighted tile is the screen's own selection
                // (under CUSTOM the nav index is a gauge row, not a tile).
                int tile = m_watercraftScreen != null
                    ? m_watercraftScreen.SelectedTile
                    : m_nav.SelectedIndex;
                RiderDefinition rider = Riders()[Mathf.Clamp(tile, 0, Riders().Count - 1)];
                RaceSelection.RiderId = rider != null ? rider.RiderId : 1;
                m_savedWatercraftIndex = Mathf.Clamp(tile, 0, Riders().Count - 1);
                // The confirmed tuning travels to the Race scene
                // (SetupRaceFromSelection → JetskiController.ApplyTuning) and
                // is persisted per watercraft for the next visit.
                RaceSelection.Tuning = m_watercraftScreen != null
                    ? m_watercraftScreen.Preset
                    : TuningPreset.Normal;
                new TuningStore(GameSave.Instance).Save(RaceSelection.RiderId, RaceSelection.Tuning);
                m_courseIds = CourseIdsFor(m_mode, m_difficulty);
                ShowScreen(MenuScreen.Course);
                break;

            case MenuScreen.Course:
                if (m_nav.SelectedIndex >= 0 && m_nav.SelectedIndex < m_courseIds.Count)
                {
                    RaceSelection.Mode = m_mode;
                    RaceSelection.Difficulty = m_difficulty;
                    RaceSelection.CourseId = m_courseIds[m_nav.SelectedIndex];
                }
                GameFlow.LoadRace();
                break;
        }
    }

    /// <summary>
    /// Task 6.4: opens the six-entry options overlay (game-shell spec "Options
    /// screen"). Created lazily under the canvas; it owns its own MenuNav and
    /// input source, plays the options track (design/reference-index.md §6) and
    /// restores the main menu with its previous focus when it closes.
    /// </summary>
    private void OpenOptionsMenu()
    {
        if (m_optionsMenu == null)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                Debug.LogError("MenuController: no Canvas; options screen not built.");
                return;
            }

            GameObject optionsGo = new GameObject("OptionsScreen");
            optionsGo.transform.SetParent(canvas.transform, false);
            m_optionsMenu = optionsGo.AddComponent<OptionsMenu>();
            m_optionsMenu.NameChangeAsset = InputAsset;
            m_optionsMenu.Initialize(InputAsset);
            m_optionsMenu.Closed += () =>
            {
                AudioManager.Instance?.PlayMusic(AudioManager.TitleTrackId);
                ShowScreen(MenuScreen.Main, m_savedMainIndex);
            };
        }

        m_optionsMenu.Open();
        AudioManager.Instance?.PlayMusic(AudioManager.OptionsTrackId);
    }

    private void OnMenuBack()
    {
        // Spec "Navigate backwards": the previous menu returns with the
        // previously selected entry focused.
        switch (m_screen)
        {
            case MenuScreen.Difficulty:
                ShowScreen(MenuScreen.Main, m_savedMainIndex);
                break;
            case MenuScreen.Watercraft:
                if (m_mode == GameMode.StuntMode)
                {
                    ShowScreen(MenuScreen.Main, m_savedMainIndex);
                }
                else
                {
                    ShowScreen(MenuScreen.Difficulty, m_savedDifficultyIndex);
                }
                break;
            case MenuScreen.Course:
                ShowScreen(MenuScreen.Watercraft, m_savedWatercraftIndex);
                break;
            case MenuScreen.Main:
            default:
                break; // nothing behind the main menu (the title lives in Boot)
        }
    }

    private void ShowScreen(MenuScreen screen, int focusIndex = 0)
    {
        m_screen = screen;
        BuildScreen();
        if (m_nav.ItemCount > 0)
        {
            m_nav.SetSelectedIndex(Mathf.Clamp(focusIndex, 0, m_nav.ItemCount - 1));
        }
    }

    private static GameMode[] MainModes()
    {
        return new[]
        {
            GameMode.Championship,
            GameMode.TimeTrials,
            GameMode.StuntMode,
            GameMode.TwoPlayerVs,
            GameMode.Options,
        };
    }

    private static RaceDifficulty[] Difficulties()
    {
        return new[] { RaceDifficulty.Normal, RaceDifficulty.Hard, RaceDifficulty.Expert };
    }

    private static IReadOnlyList<RiderDefinition> Riders()
    {
        return RiderDefinition.DefaultRoster;
    }

    private static string ModeLabel(GameMode mode)
    {
        switch (mode)
        {
            case GameMode.TimeTrials: return "TIME TRIALS";
            case GameMode.StuntMode: return "STUNT MODE";
            case GameMode.TwoPlayerVs: return "2P VS.";
            case GameMode.Options: return "OPTIONS";
            default: return "CHAMPIONSHIP";
        }
    }

    /// <summary>
    /// Courses offered in the wizard's last step: championship circuits follow
    /// the selected difficulty (Normal 6 / Hard 7 / Expert 8,
    /// CourseLibrary), Time Trials opens every lap course, Stunt Mode adds the
    /// open dolphin-park practice area.
    /// </summary>
    private static IReadOnlyList<string> CourseIdsFor(GameMode mode, RaceDifficulty difficulty)
    {
        switch (mode)
        {
            case GameMode.Championship:
            case GameMode.TwoPlayerVs:
                if (difficulty == RaceDifficulty.Hard)
                {
                    return CourseLibrary.HardCircuit;
                }
                if (difficulty == RaceDifficulty.Expert)
                {
                    return CourseLibrary.ExpertCircuit;
                }
                return CourseLibrary.NormalCircuit;

            case GameMode.TimeTrials:
            case GameMode.StuntMode:
            default:
                List<string> ids = new List<string>();
                foreach (CourseDefinition course in CourseLibrary.All)
                {
                    if (mode == GameMode.StuntMode || course.IsLapCourse)
                    {
                        ids.Add(course.CourseId);
                    }
                }
                return ids;
        }
    }

    // --- Screen construction (plain uGUI; styled screens arrive with 6.7) ----

    private void BuildScreen()
    {
        if (m_screenRoot != null)
        {
            Destroy(m_screenRoot.gameObject);
        }
        m_entryTexts.Clear();
        // Task 6.7: the styled screens are children of the root above; drop
        // the references so OnSelectionChanged cannot touch destroyed objects.
        m_watercraftScreen = null;
        m_nav.VerticalMovesFocus = true;
        m_nav.ItemCount = 0;

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("MenuController: no Canvas in parents; menu UI not built.");
            return;
        }

        RectTransform root = new GameObject("Screen").AddComponent<RectTransform>();
        root.SetParent(canvas.transform, false);
        m_screenRoot = root;
        Stretch(root);

        switch (Role)
        {
            case MenuRole.Title:
                BuildTitleScreen();
                break;
            case MenuRole.MainMenu:
                BuildMenuScreen();
                break;
            case MenuRole.RacePause:
                // The race scene shows no menu screen; the pause overlay is
                // built once and toggled (BuildPauseOverlay).
                break;
        }
    }

    private void BuildTitleScreen()
    {
        CreateText("Title", "WAVE RACE 86", 96, TextWhite,
            new Vector2(0.5f, 0.58f), TextAnchor.MiddleCenter);
        CreateText("PressStart", "PRESS  A  /  START", 36, AccentLime,
            new Vector2(0.5f, 0.40f), TextAnchor.MiddleCenter);
        CreateText("Hints", "(A) ENTER", 24, DimWhite,
            new Vector2(0.5f, 0.08f), TextAnchor.MiddleCenter);
    }

    private void BuildMenuScreen()
    {
        switch (m_screen)
        {
            case MenuScreen.Main:
                CreateText("TitleBar", "WAVE RACE 86", 44, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                CreateText("Hints", "(A) ENTER    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.06f), TextAnchor.MiddleCenter);
                AddEntries(ModeEntryLabels(), 0.72f, 0.10f, 40);
                break;

            case MenuScreen.Difficulty:
                CreateText("TitleBar", ModeLabel(m_mode) + "  —  DIFFICULTY", 40, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                CreateText("Hints", "(A) ENTER    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.06f), TextAnchor.MiddleCenter);
                AddEntries(new[] { "NORMAL", "HARD", "EXPERT" }, 0.66f, 0.12f, 38);
                break;

            case MenuScreen.Watercraft:
                BuildWatercraftScreen();
                break;

            case MenuScreen.Course:
                CreateText("TitleBar", "COURSE SELECT", 40, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                CreateText("Hints", "(A) ENTER    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.06f), TextAnchor.MiddleCenter);
                List<string> courseLabels = new List<string>();
                foreach (string courseId in m_courseIds)
                {
                    courseLabels.Add(CourseLibrary.DisplayName(courseId).ToUpperInvariant());
                }
                if (courseLabels.Count == 0)
                {
                    courseLabels.Add("NO COURSES FOUND");
                }
                AddEntries(courseLabels, 0.78f, 0.085f, 30);
                break;
        }
    }

    /// <summary>
    /// Task 6.7: builds the styled Watercraft Select screen (4 thumbnails +
    /// NORMAL/CUSTOM tuning tabs + rider preview, specs/menu-visual-design)
    /// under the wizard's screen root and registers its focusables with
    /// MenuNav: the four tiles on NORMAL, the three gauges on CUSTOM. The
    /// watercraft's saved tuning (TuningStore, task 3.4) seeds the gauges so
    /// CUSTOM reopens where the player left it.
    /// </summary>
    private void BuildWatercraftScreen()
    {
        int tile = Mathf.Clamp(m_savedWatercraftIndex, 0, Riders().Count - 1);
        m_watercraftScreen = new WatercraftSelectScreen(m_screenRoot, Riders(), tile);
        m_watercraftScreen.Theme = Theme;
        m_watercraftScreen.TitleBarPrefab = TitleBarPrefab;
        m_watercraftScreen.TuningSliderPrefab = TuningSliderPrefab;
        m_watercraftScreen.ThumbnailTilePrefab = ThumbnailTilePrefab;
        m_watercraftScreen.BackdropSprite = BackdropSprite;
        m_watercraftScreen.PreviewPlateSprite = PreviewPlateSprite;
        m_watercraftScreen.SliderTrackSprite = SliderTrackSprite;
        m_watercraftScreen.SliderMarkerSprite = SliderMarkerSprite;
        m_watercraftScreen.Build();

        // Seed the gauges from the watercraft's saved tuning (NORMAL preset
        // when nothing is stored — TuningStore.Load).
        int riderId = Riders()[tile] != null ? Riders()[tile].RiderId : tile + 1;
        m_watercraftScreen.SetPreset(new TuningStore(GameSave.Instance).Load(riderId));

        // Focusables depend on the tab: tiles (NORMAL) or gauges (CUSTOM).
        // Both are horizontal rows, so vertical input never steps the list —
        // on CUSTOM it sweeps the focused gauge instead (Update).
        m_nav.VerticalMovesFocus = false;
        m_nav.ItemCount = m_watercraftScreen.IsCustom
            ? WatercraftSelectScreen.SliderCount
            : Riders().Count;
    }

    /// <summary>
    /// Task 6.7 / game-shell spec "Switch tabs": flips the NORMAL/CUSTOM tab,
    /// re-registers the new tab's focusables and moves focus to its first
    /// selectable entry (tile 0 / gauge 0).
    /// </summary>
    private void SetTuningTab(bool custom)
    {
        if (m_watercraftScreen == null)
        {
            return;
        }
        m_watercraftScreen.SetTab(custom);
        m_nav.ItemCount = custom
            ? WatercraftSelectScreen.SliderCount
            : Riders().Count;
        m_nav.SetSelectedIndex(0); // first selectable entry of the new tab
    }

    private static string[] ModeEntryLabels()
    {
        return new[] { "CHAMPIONSHIP", "TIME TRIALS", "STUNT MODE", "2P VS.", "OPTIONS" };
    }

    /// <summary>
    /// Adds a centered vertical stack of focusable entry texts covering
    /// [centerY - span/2, centerY + span/2] and registers them with MenuNav.
    /// </summary>
    private void AddEntries(IReadOnlyList<string> labels, float centerY, float span, float size)
    {
        for (int i = 0; i < labels.Count; i++)
        {
            float t = labels.Count == 1 ? 0.5f : (float)i / (labels.Count - 1);
            float y = centerY + span * (0.5f - t);
            m_entryTexts.Add(CreateText(
                "Entry" + i, labels[i], size, TextWhite,
                new Vector2(0.5f, y), TextAnchor.MiddleCenter));
        }
        m_nav.ItemCount = m_entryTexts.Count;
        if (m_nav.ItemCount > 0)
        {
            m_nav.SetSelectedIndex(0);
        }
    }

    private void OnSelectionChanged(int index)
    {
        // Task 6.7: on the styled Watercraft Select screen the nav index is
        // the focused tile (NORMAL) or gauge row (CUSTOM); mirror it so the
        // green frame / 1P marker / gauge highlight follow the focus.
        if (m_watercraftScreen != null && m_screen == MenuScreen.Watercraft)
        {
            if (m_watercraftScreen.IsCustom)
            {
                m_watercraftScreen.SetSliderFocus(index);
            }
            else
            {
                m_watercraftScreen.SetSelectedTile(index);
            }
            return;
        }

        for (int i = 0; i < m_entryTexts.Count; i++)
        {
            if (m_entryTexts[i] != null)
            {
                m_entryTexts[i].color = i == index ? AccentLime : TextWhite;
            }
        }
    }

    // --- RacePause role: race setup + pause menu -----------------------------

    private void SetupRaceFromSelection()
    {
        m_raceManager = FindFirstObjectByType<RaceManager>();
        m_courseOut = FindFirstObjectByType<CourseOutTracker>();
        m_jetski = FindFirstObjectByType<JetskiController>();

        if (m_jetski != null)
        {
            // Steering reads the same input abstraction as the menus
            // (design.md Decision 7); the rider's ratings scale the control.
            m_jetski.Input = m_source;
            RiderDefinition rider = RiderDefinition.GetDefaultRider(RaceSelection.RiderId);
            if (rider != null)
            {
                m_jetski.ApplyRider(rider);
            }
            // Task 6.7: the tuning confirmed on Watercraft Select (NORMAL or
            // the player's CUSTOM axes) drives the craft's handling.
            m_jetski.ApplyTuning(RaceSelection.Tuning);
        }

        if (m_raceManager != null)
        {
            // Full 4-rider roster (player + the three default rider ids); the
            // AI watercraft objects arrive with course instantiation.
            m_raceManager.SetupRace(m_roster, RaceSelection.RiderId);
        }
        else
        {
            Debug.LogWarning("MenuController: no RaceManager in the Race scene; race not set up.");
        }
    }

    private void BuildPauseOverlay()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("MenuController: no Canvas in parents; pause overlay not built.");
            return;
        }

        GameObject overlay = new GameObject("PauseOverlay");
        overlay.transform.SetParent(canvas.transform, false);
        m_pauseOverlay = overlay;

        RectTransform rect = overlay.AddComponent<RectTransform>();
        Stretch(rect);

        // Dim the race view behind the menu (menu-style.md plates come with 6.6).
        Image dim = overlay.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.65f);

        RectTransform content = new GameObject("Content").AddComponent<RectTransform>();
        content.SetParent(overlay.transform, false);
        content.anchorMin = new Vector2(0.5f, 0.5f);
        content.anchorMax = new Vector2(0.5f, 0.5f);
        content.sizeDelta = new Vector2(600f, 500f);

        CreateTextIn(content, "PauseTitle", "PAUSED", 48, TextWhite,
            new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
        CreateTextIn(content, "Hints", "(A) ENTER", 22, DimWhite,
            new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);

        // The four WR64 pause entries (research-log 6.1 / spec "Pause menu").
        string[] labels = { "CONTINUE", "RETIRE", "START FROM BEGINNING", "QUIT THE GAME" };
        for (int i = 0; i < labels.Length; i++)
        {
            float y = 0.72f - i * 0.17f;
            Text text = CreateTextIn(content, "Entry" + i, labels[i], 34, TextWhite,
                new Vector2(0.5f, y), TextAnchor.MiddleCenter);
            m_entryTexts.Add(text);
        }

        overlay.SetActive(false);
    }

    private void TogglePause()
    {
        if (m_racePaused)
        {
            ResumeRace();
        }
        else if (m_raceManager != null)
        {
            OpenPauseMenu();
        }
    }

    private void OpenPauseMenu()
    {
        m_racePaused = true;

        // Freeze the race: RaceManager, the Course Out counter and the jetski
        // all self-drive through Update; disabling them keeps state, position
        // and countdown untouched so Continue resumes exactly here (spec
        // "Pause and continue").
        if (m_raceManager != null)
        {
            m_raceManager.enabled = false;
        }
        if (m_courseOut != null)
        {
            m_courseOut.enabled = false;
        }
        if (m_jetski != null)
        {
            m_jetski.enabled = false;
        }

        m_pauseOverlay.SetActive(true);
        m_nav.ItemCount = 4;
        m_nav.SetSelectedIndex(0);
    }

    private void ResumeRace()
    {
        m_racePaused = false;
        m_pauseOverlay.SetActive(false);
        m_nav.ItemCount = 0;

        if (m_raceManager != null)
        {
            m_raceManager.enabled = true;
        }
        if (m_courseOut != null)
        {
            m_courseOut.enabled = true;
        }
        if (m_jetski != null)
        {
            m_jetski.enabled = true;
        }
    }

    private void ActivatePauseEntry(int index)
    {
        switch (index)
        {
            case 0: // CONTINUE — resume from the same position and elapsed time.
                ResumeRace();
                break;

            case 1: // RETIRE — quit the race with zero points (WR64 manual).
                RetirePlayer();
                ResumeRace();
                break;

            case 2: // START FROM BEGINNING — same watercraft, same difficulty.
                if (m_raceManager != null)
                {
                    m_raceManager.SetupRace(m_roster, RaceSelection.RiderId);
                }
                ResumeRace();
                break;

            case 3: // QUIT THE GAME — back to the menu; the circuit is abandoned.
                GameFlow.LoadMenu();
                break;
        }
    }

    /// <summary>
    /// Retires the player through the existing public Course Out API: leaving
    /// the perimeter and ticking the counter to <see cref="Constants.CourseOutCount"/>
    /// makes <see cref="RaceState"/> retire the racer (0 points), which ends the
    /// race on the next RaceManager tick. No new public method is added to the
    /// pure rules code (design/assumptions-log.md task 6.1).
    /// </summary>
    private void RetirePlayer()
    {
        if (m_courseOut == null)
        {
            Debug.LogWarning("MenuController: no CourseOutTracker wired; cannot retire.");
            return;
        }

        m_courseOut.ReportOutside();
        float interval = m_courseOut.CountInterval;
        for (int i = 0; i < Constants.CourseOutCount; i++)
        {
            m_courseOut.Tick(interval);
            if (m_raceManager != null && m_raceManager.PlayerState != null
                && m_raceManager.PlayerState.Outcome != RaceOutcome.Racing)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Task 6.7: a Championship race ended — submit the finish order to the
    /// circuit and show the Circuit Ranking screen over the frozen race.
    /// One-shot: the ranking stays until A returns to the menu.
    /// </summary>
    private void OnChampionshipRaceEnded(RacePhase phase, int position)
    {
        if (m_rankingShown || m_championshipCircuit == null || m_raceManager == null)
        {
            return;
        }
        m_championshipCircuit.SubmitRaceResult(m_raceManager.FinishOrder);
        ShowCircuitRanking();
    }

    /// <summary>
    /// Builds the styled Circuit Ranking screen (teal plate, four standings
    /// rows, POINTS NEEDED TO ADVANCE line) under the race canvas and freezes
    /// the finished race behind it (spec scenario "Show rankings").
    /// </summary>
    private void ShowCircuitRanking()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        RectTransform canvasRect = canvas != null ? canvas.GetComponent<RectTransform>() : null;
        if (canvasRect == null)
        {
            Debug.LogError("MenuController: no Canvas in parents; circuit ranking not built.");
            return;
        }

        m_rankingScreen = new CircuitRankingScreen(canvasRect, m_championshipCircuit);
        m_rankingScreen.Theme = Theme;
        m_rankingScreen.RankingRowPrefab = RankingRowPrefab;
        m_rankingScreen.PlateRankingSprite = PlateRankingSprite;
        m_rankingScreen.BackdropSprite = BackdropSprite;
        m_rankingScreen.SeparatorSprite = SeparatorSprite;
        m_rankingScreen.Build();

        m_rankingShown = true;
        m_nav.ItemCount = 0; // the ranking swallows navigation; A returns (Update)
        if (m_raceManager != null)
        {
            m_raceManager.enabled = false;
        }
        if (m_jetski != null)
        {
            m_jetski.enabled = false;
        }
        if (m_courseOut != null)
        {
            m_courseOut.enabled = false;
        }
    }

    // --- uGUI helpers ---------------------------------------------------------

    private static Font MenuFont()
    {
        // Unity 6 built-in font (Liberation Sans based, design.md §10 "Fonts
        // are built-in"); cached because GetBuiltinResource allocates.
        if (s_font == null)
        {
            s_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        return s_font;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private Text CreateText(string name, string content, float size, Color color,
        Vector2 anchoredPosition, TextAnchor anchor)
    {
        return CreateTextIn(m_screenRoot, name, content, size, color, anchoredPosition, anchor);
    }

    private Text CreateTextIn(RectTransform parent, string name, string content, float size,
        Color color, Vector2 anchoredPosition, TextAnchor anchor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        Text text = go.AddComponent<Text>();
        text.font = MenuFont();
        text.fontSize = Mathf.RoundToInt(size);
        text.color = color;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = content;

        // Dark outline for readability (menu-style.md "Typography"); uGUI does
        // this with an Outline component, not a Text property.
        Outline outline = go.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(size * 0.03f, -size * 0.03f);

        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = anchoredPosition;
        rect.sizeDelta = new Vector2(0f, size * 1.6f);
        rect.anchoredPosition = Vector2.zero;
        return text;
    }

    private static bool Pressed(bool now, ref bool wasPressed)
    {
        bool pressed = now && !wasPressed;
        wasPressed = now;
        return pressed;
    }
}
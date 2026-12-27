// Wave Race 86 — Time Trials mode (OpenSpec task 6.4).
//
// Binding from openspec/changes/build-wave-race-86/specs/game-modes/spec.md
// "Time Trials": "Time Trials SHALL race a single unlocked course against the
// best time with 1/1000-second precision and MUST offer a 5-choice pause menu
// (Continue, Restart, Watercraft Select, Course Select, Quit The Game)."
// Scenario "New record": finishing 0.001 s faster than the stored best opens
// the initials entry screen and shows the new time on the results screen.
// "Initials and records": rankings store Normal ("N") or Custom ("C") markers —
// only Normal-wave runs rank (WaveConditions.IsRanked), custom-wave runs get
// the "C" slot (design/assumptions-log.md task 6.4).
//
// The pure <see cref="TimeTrial"/> class owns the clock (milliseconds, 1/1000 s
// precision), the record submission and the 5-entry pause vocabulary; it is
// headless-testable. <see cref="TimeTrialPauseMenu"/> is the uGUI driver for
// the 5-choice pause overlay (design.md Decision 10: plain uGUI, built in
// code); MenuController disables its generic 4-entry pause menu while a time
// trial runs (assumptions-log task 6.4).

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WaveRace86; // CourseVariant, WaveCondition, WaveConditions

/// <summary>
/// One time-trial run: elapsed time with 1/1000-second precision against the
/// stored best record of a single course. Pure rules; the record persistence
/// goes through <see cref="RecordStore"/> (real JSON SaveService in
/// production).
/// </summary>
public sealed class TimeTrial
{
    /// <summary>The 5 pause entries required by the spec — exact order and
    /// labels (WR64 time-trial pause menu, research-log 6.4).</summary>
    public static readonly IReadOnlyList<string> PauseMenuEntries = new[]
    {
        "CONTINUE",
        "RESTART",
        "WATERCRAFT SELECT",
        "COURSE SELECT",
        "QUIT THE GAME",
    };

    private readonly RecordStore m_records;
    private double m_elapsedSeconds;
    private bool m_running;
    private string m_courseId;
    private CourseVariant m_variant = CourseVariant.Standard;
    private WaveCondition m_condition = WaveCondition.Normal;
    private long m_lastSubmittedMillis = -1;
    private bool m_lastSubmitIsRecord;

    public TimeTrial(RecordStore records)
    {
        m_records = records ?? throw new ArgumentNullException(nameof(records));
    }

    /// <summary>The course being raced; null before the first Start.</summary>
    public string CourseId => m_courseId;

    /// <summary>Orientation variant of the run: the caller passes the player's
    /// options orientation (TimeTrialRunner, task 6.9) — records key on
    /// (courseId, variant).</summary>
    public CourseVariant Variant => m_variant;

    /// <summary>The wave condition the run uses; decides the N/C record slot
    /// on submit.</summary>
    public WaveCondition Condition => m_condition;

    /// <summary>True while the clock runs.</summary>
    public bool IsRunning => m_running;

    /// <summary>Elapsed time in whole milliseconds (1/1000 s precision, spec).
    /// Floor of the accumulated double so frame deltas never round up.</summary>
    public long ElapsedMillis => (long)Math.Floor(m_elapsedSeconds * 1000.0);

    /// <summary>The stored best record of this course/slot, or null when
    /// nothing valid is stored ("race against the best time" with no best
    /// yet).</summary>
    public CourseRecord BestRecord
    {
        get
        {
            return m_courseId == null
                ? null
                : m_records.Load(m_courseId, m_variant, RecordSlotFor(m_condition));
        }
    }

    /// <summary>The stored best time in milliseconds, or -1 when no record
    /// exists yet.</summary>
    public long BestMillis
    {
        get
        {
            CourseRecord best = BestRecord;
            return best != null ? best.BestTimeMillis : -1;
        }
    }

    /// <summary>The time of the most recent SubmitRun, or -1 before the first
    /// submit (the results screen shows it next to the initials entry).</summary>
    public long LastSubmittedMillis => m_lastSubmittedMillis;

    /// <summary>True when the most recent SubmitRun set a new record (the
    /// initials entry screen opens per the spec scenario).</summary>
    public bool LastSubmitIsRecord => m_lastSubmitIsRecord;

    /// <summary>True when the CURRENT elapsed time would beat the stored best
    /// (or no record exists yet): the driver checks this at race end to decide
    /// whether the initials entry screen opens (spec "New record").</summary>
    public bool IsNewRecord
    {
        get
        {
            return m_courseId != null && (BestMillis < 0 || ElapsedMillis < BestMillis);
        }
    }

    /// <summary>Starts (or restarts on the same course) a run: clock to zero,
    /// running.</summary>
    public void Start(string courseId, CourseVariant variant = CourseVariant.Standard,
        WaveCondition condition = WaveCondition.Normal)
    {
        m_courseId = courseId;
        m_variant = variant;
        m_condition = condition;
        m_elapsedSeconds = 0d;
        m_running = true;
    }

    /// <summary>Advances the clock while running (the Race scene driver calls
    /// this per frame; the self-test drives it with synthetic deltas).</summary>
    public void Tick(float deltaTime)
    {
        if (m_running && deltaTime > 0f)
        {
            m_elapsedSeconds += deltaTime;
        }
    }

    /// <summary>Stops the clock without submitting (e.g. quitting to the
    /// menu).</summary>
    public void Stop()
    {
        m_running = false;
    }

    /// <summary>Pause entry "Restart": same course/variant/condition, clock to
    /// zero, running again.</summary>
    public void Restart()
    {
        m_elapsedSeconds = 0d;
        m_running = true;
    }

    /// <summary>
    /// Submits the finished run's time. The record slot follows the wave
    /// condition: ranked ("N") only for ranked conditions (Normal —
    /// WaveConditions.IsRanked), otherwise the custom ("C") slot, so a custom
    /// run never overwrites a ranked record. Returns true when the time is a
    /// NEW record — nothing stored or strictly faster than the best (spec:
    /// "finishes 0.001 s faster") — which opens the initials entry screen;
    /// false keeps the stored record untouched.
    /// </summary>
    public bool SubmitRun(string initials)
    {
        if (m_courseId == null)
        {
            return false;
        }

        m_running = false;
        bool isRecord = m_records.Submit(
            m_courseId, m_variant, RecordSlotFor(m_condition), ElapsedMillis, initials);
        m_lastSubmittedMillis = ElapsedMillis;
        m_lastSubmitIsRecord = isRecord;
        return isRecord;
    }

    /// <summary>The record slot a wave condition ranks in: Normal → Ranked
    /// ("N"), Calm/Wild → Custom ("C").</summary>
    public static RecordSlot RecordSlotFor(WaveCondition condition)
    {
        return WaveConditions.IsRanked(condition) ? RecordSlot.Ranked : RecordSlot.Custom;
    }
}

/// <summary>
/// uGUI driver for the Time Trials 5-choice pause menu (spec "Time Trials"):
/// builds its own overlay under the Race scene canvas, freezes the race while
/// open (same disable-the-drivers pattern as MenuController's pause menu) and
/// raises <see cref="EntryActivated"/> with the index into
/// <see cref="TimeTrial.PauseMenuEntries"/>. MenuController owns the generic
/// 4-entry pause menu and stays out of the way while this menu is active
/// (design/assumptions-log.md task 6.4).
/// </summary>
public class TimeTrialPauseMenu : MonoBehaviour
{
    // Palette from design/menu-style.md via MenuController (6.6 brings the
    // MenuTheme ScriptableObject).
    private static readonly Color AccentLime = new Color(0.714f, 0.898f, 0.165f);
    private static readonly Color TextWhite = new Color(0.910f, 1.000f, 1.000f);
    private static readonly Color DimWhite = new Color(0.750f, 0.800f, 0.800f);

    private MenuNav m_nav;
    private InputSystemSource m_source;
    private RectTransform m_overlay;
    private readonly List<Text> m_entryTexts = new List<Text>();
    private bool m_open;
    private bool m_prevPause;
    private bool m_prevSubmit;

    /// <summary>Fires when a pause entry is activated, after the menu closed;
    /// the index addresses <see cref="TimeTrial.PauseMenuEntries"/>.</summary>
    public event Action<int> EntryActivated;

    /// <summary>True while the pause overlay is open.</summary>
    public bool IsOpen => m_open;

    /// <summary>Wires the input source and builds the overlay (hidden). Called
    /// by MenuController when the Race scene starts in Time Trials mode.</summary>
    public void Initialize(InputActionAsset inputAsset)
    {
        if (m_nav == null)
        {
            m_nav = GetComponent<MenuNav>() ?? gameObject.AddComponent<MenuNav>();
        }
        if (inputAsset != null && m_source == null)
        {
            m_source = new InputSystemSource(inputAsset);
            m_nav.SetSource(m_source);
            m_nav.SelectionChanged += OnSelectionChanged;
        }
        if (m_overlay == null)
        {
            BuildOverlay();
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

    private void Update()
    {
        if (m_source == null)
        {
            return;
        }

        bool pause = m_source.Pause && !m_prevPause;
        m_prevPause = m_source.Pause;
        bool submit = m_source.Submit && !m_prevSubmit;
        m_prevSubmit = m_source.Submit;

        if (pause)
        {
            if (m_open)
            {
                Close(); // Start while paused resumes (CONTINUE semantics)
            }
            else
            {
                Open();
            }
            return;
        }

        if (m_open && submit && m_nav != null && m_nav.SelectedIndex >= 0)
        {
            Activate(m_nav.SelectedIndex);
        }
    }

    /// <summary>Opens the pause overlay and freezes the race (RaceManager,
    /// Course Out counter and jetski keep their state — CONTINUE resumes
    /// exactly here).</summary>
    public void Open()
    {
        if (m_open)
        {
            return;
        }

        m_open = true;
        SetRaceDriversEnabled(false);
        if (m_overlay != null)
        {
            m_overlay.gameObject.SetActive(true);
        }
        if (m_nav != null)
        {
            m_nav.ItemCount = TimeTrial.PauseMenuEntries.Count;
            m_nav.SetSelectedIndex(0);
        }
    }

    /// <summary>Closes the overlay and unfreezes the race.</summary>
    public void Close()
    {
        if (!m_open)
        {
            return;
        }

        m_open = false;
        SetRaceDriversEnabled(true);
        if (m_overlay != null)
        {
            m_overlay.gameObject.SetActive(false);
        }
    }

    private void Activate(int index)
    {
        Close();
        EntryActivated?.Invoke(index);
    }

    private void SetRaceDriversEnabled(bool enabled)
    {
        RaceManager raceManager = FindFirstObjectByType<RaceManager>();
        if (raceManager != null)
        {
            raceManager.enabled = enabled;
        }
        CourseOutTracker courseOut = FindFirstObjectByType<CourseOutTracker>();
        if (courseOut != null)
        {
            courseOut.enabled = enabled;
        }
        JetskiController jetski = FindFirstObjectByType<JetskiController>();
        if (jetski != null)
        {
            jetski.enabled = enabled;
        }
    }

    private void BuildOverlay()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("TimeTrialPauseMenu: no Canvas in parents; pause menu not built.");
            return;
        }

        GameObject overlay = new GameObject("TimeTrialPauseOverlay");
        overlay.transform.SetParent(canvas.transform, false);
        RectTransform rect = overlay.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        m_overlay = rect;

        Image dim = overlay.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.65f);

        RectTransform content = new GameObject("Content").AddComponent<RectTransform>();
        content.SetParent(overlay.transform, false);
        content.anchorMin = new Vector2(0.5f, 0.5f);
        content.anchorMax = new Vector2(0.5f, 0.5f);
        content.sizeDelta = new Vector2(600f, 500f);

        CreateTextIn(content, "PauseTitle", "TIME TRIAL — PAUSED", 44, TextWhite,
            new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
        CreateTextIn(content, "Hints", "(A) ENTER    (B) RESUME", 22, DimWhite,
            new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);

        // The five spec entries, exact order (TimeTrial.PauseMenuEntries).
        IReadOnlyList<string> labels = TimeTrial.PauseMenuEntries;
        for (int i = 0; i < labels.Count; i++)
        {
            float y = 0.74f - i * 0.14f;
            m_entryTexts.Add(CreateTextIn(content, "Entry" + i, labels[i], 30, TextWhite,
                new Vector2(0.5f, y), TextAnchor.MiddleCenter));
        }

        overlay.SetActive(false);
    }

    private void OnSelectionChanged(int index)
    {
        for (int i = 0; i < m_entryTexts.Count; i++)
        {
            if (m_entryTexts[i] != null)
            {
                m_entryTexts[i].color = i == index ? AccentLime : TextWhite;
            }
        }
    }

    private Text CreateTextIn(RectTransform parent, string name, string content, float size,
        Color color, Vector2 anchoredPosition, TextAnchor anchor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        Text text = go.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = Mathf.RoundToInt(size);
        text.color = color;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = content;

        Outline outline = go.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(size * 0.03f, -size * 0.03f);

        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = anchoredPosition;
        rect.sizeDelta = new Vector2(0f, size * 1.6f);
        rect.anchoredPosition = Vector2.zero;
        return text;
    }
}
/// <summary>
/// Race-scene driver for one time-trial run (task 6.4): MenuController adds
/// this for <see cref="RaceSelection.Mode"/> == TimeTrials. It ticks the pure
/// <see cref="TimeTrial"/> clock every frame and, when the race ends, submits
/// the time — opening the gamepad initials pad (spec "New record" / "Enter
/// initials") only when the run actually beats the stored best. The results
/// screen itself arrives with task 6.7.
/// </summary>
public class TimeTrialRunner : MonoBehaviour
{
    [Tooltip("Course slug; defaults to RaceSelection.CourseId at Start.")]
    public string CourseId;

    private TimeTrial m_trial;
    private OptionsStore m_options;
    private InitialsEntryMenu m_pad;
    private GameObject m_padGo;

    /// <summary>The rules instance (null before Awake).</summary>
    public TimeTrial Trial => m_trial;

    private void Awake()
    {
        m_options = new OptionsStore(GameSave.Instance);
        m_trial = new TimeTrial(new RecordStore(GameSave.Instance));
    }

    private void Start()
    {
        if (string.IsNullOrEmpty(CourseId))
        {
            CourseId = RaceSelection.CourseId;
        }

        GameOptions options = m_options.Load();
        // Task 6.9: Time Trials run the orientation the player picked in
        // Options → COURSE ORIENTATION. RecordStore keys records by
        // (courseId, variant), so each orientation keeps its own best time
        // (spec scenario "Separate records").
        m_trial.Start(CourseId, options.CourseOrientation, options.WaveCondition);

        RaceManager raceManager = FindFirstObjectByType<RaceManager>();
        if (raceManager != null)
        {
            raceManager.RaceEnded += OnRaceEnded;
        }
        else
        {
            Debug.LogWarning("TimeTrialRunner: no RaceManager in the Race scene.");
        }
    }

    private void Update()
    {
        m_trial?.Tick(Time.deltaTime);
    }

    private void OnRaceEnded(RacePhase phase, int position)
    {
        m_trial.Stop();
        if (!m_trial.IsNewRecord)
        {
            return; // no record: nothing to enter, results come with task 6.7
        }
        OpenInitialsPad();
    }

    private void OpenInitialsPad()
    {
        if (m_padGo != null)
        {
            return;
        }

        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("TimeTrialRunner: no Canvas; initials pad not shown.");
            return;
        }

        MenuController menu = FindFirstObjectByType<MenuController>();
        m_padGo = new GameObject("InitialsEntry");
        m_padGo.transform.SetParent(canvas.transform, false);
        m_pad = m_padGo.AddComponent<InitialsEntryMenu>();
        m_pad.Initialize(menu != null ? menu.InputAsset : null, "NEW RECORD!", "CONFIRM");
        m_pad.Confirmed += initials =>
        {
            // Strictly faster than the stored best → stored with these initials.
            m_trial.SubmitRun(initials);
            m_padGo = null;
            m_pad = null;
        };
        m_pad.Cancelled += () =>
        {
            // Cancelled: keep the run's time unsubmitted (no record entry).
            m_padGo = null;
            m_pad = null;
        };
        m_pad.Open(m_options.Load().Initials);
    }
}

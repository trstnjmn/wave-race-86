// Wave Race 86 — options screen and initials entry (OpenSpec tasks 6.4/6.9).
//
// Binding from openspec/changes/build-wave-race-86/specs/game-shell-and-flow/
// spec.md "Options screen": "The Options screen SHALL offer Name Change, See
// Records, Wave Conditions, Sound, Erase Course Records and Save And Load."
// Scenario "Open options": all six options are listed and the current values
// are visible (the status line under the title). Task 6.9 (design.md Decision
// 11) adds a seventh entry, COURSE ORIENTATION, with the 4-variant selector
// (Standard/Mirrored/Reversed/MirroredReversed) for Time Trials and 2P VS;
// the six spec entries keep their relative order and wording.
//
// specs/game-modes/spec.md "Options and records": name changes, viewing time
// and score records, wave conditions, sound settings, erasing course records
// and save/load of watercraft and record data. Scenario "Erase records":
// confirming removes the selected course's times from the saved data (a
// YES/NO confirm step precedes the erase).
// specs/game-modes/spec.md "Initials and records": "A new record SHALL accept
// 3 initials via gamepad" — <see cref="InitialsEntryMenu"/> is the gamepad
// A–Z pad shared by the options "Name Change" flow and the time-trial new-
// record flow (TimeTrialRunner opens it after a record submit).
//
// Persistence goes through OptionsStore/RecordStore over GameSave.Instance —
// the real JSON SaveService (persistentDataPath), so every change here
// survives an application restart (spec "Persistence"). Plain uGUI built in
// code (design.md Decision 10), same palette/helpers as MenuController.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WaveRace86; // WaveCondition, WaveConditions, WaveSettings, CourseLibrary

/// <summary>
/// The options entries: the six from the game-shell spec "Options screen" in
/// their exact order, plus the task 6.9 COURSE ORIENTATION entry (design.md
/// Decision 11) directly after WAVE CONDITIONS. Sub-screens are driven by
/// <see cref="OptionsMenu"/>.
/// </summary>
public static class OptionsEntries
{
    public static readonly IReadOnlyList<string> Labels = new[]
    {
        "NAME CHANGE",
        "SEE RECORDS",
        "WAVE CONDITIONS",
        "COURSE ORIENTATION",
        "SOUND",
        "ERASE COURSE RECORDS",
        "SAVE AND LOAD",
    };

    /// <summary>The four course orientations the selector offers, in enum
    /// order (task 6.9, design.md Decision 11).</summary>
    public static IReadOnlyList<string> OrientationLabels()
    {
        return new[] { "STANDARD", "MIRRORED", "REVERSED", "MIRRORED REVERSED" };
    }

    /// <summary>The A–Z letters of the initials pad, in order.</summary>
    public static IReadOnlyList<string> Letters()
    {
        List<string> letters = new List<string>(26);
        for (char c = 'A'; c <= 'Z'; c++)
        {
            letters.Add(c.ToString());
        }
        return letters;
    }
}

/// <summary>
/// Gamepad 3-initials entry pad (spec "Initials and records"): a vertical list
/// of A–Z plus a confirm entry; A stamps the focused letter into the active
/// slot and advances, B cancels. Reused by the options "Name Change" flow and
/// the time-trial new-record flow. Builds its own overlay + MenuNav on its own
/// GameObject so it never fights MenuController's navigation.
/// </summary>
public class InitialsEntryMenu : MonoBehaviour
{
    private static readonly Color AccentLime = new Color(0.714f, 0.898f, 0.165f);
    private static readonly Color TextWhite = new Color(0.910f, 1.000f, 1.000f);
    private static readonly Color DimWhite = new Color(0.750f, 0.800f, 0.800f);

    private MenuNav m_nav;
    private InputSystemSource m_source;
    private RectTransform m_overlay;
    private Text m_slotsText;
    private readonly List<Text> m_entryTexts = new List<Text>();
    private readonly char[] m_slots = { 'A', 'A', 'A' };
    private int m_slot; // 0..2 active letter slot; 3 = all stamped, confirm armed
    private bool m_prevSubmit;
    private bool m_prevCancel;
    private string m_confirmLabel = "CONFIRM";

    /// <summary>Fires with the entered initials when the pad is confirmed.</summary>
    public event Action<string> Confirmed;

    /// <summary>Fires when B cancels without confirming.</summary>
    public event Action Cancelled;

    /// <summary>True while the pad overlay is open.</summary>
    public bool IsOpen => m_overlay != null && m_overlay.gameObject.activeSelf;

    /// <summary>The initials stamped so far (unconfirmed, A-filled remainder).</summary>
    public string CurrentInitials => new string(m_slots);

    /// <summary>Builds the pad overlay (hidden until Open). Call once.</summary>
    public void Initialize(InputActionAsset inputAsset, string title, string confirmLabel)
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
        if (confirmLabel != null)
        {
            m_confirmLabel = confirmLabel;
        }
        if (m_overlay == null)
        {
            BuildOverlay(title);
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
        if (m_source == null || !IsOpen)
        {
            return;
        }

        bool submit = m_source.Submit && !m_prevSubmit;
        m_prevSubmit = m_source.Submit;
        bool cancel = m_source.Cancel && !m_prevCancel;
        m_prevCancel = m_source.Cancel;

        if (cancel)
        {
            Close();
            Cancelled?.Invoke();
            return;
        }

        if (!submit || m_nav == null || m_nav.SelectedIndex < 0)
        {
            return;
        }

        int count = OptionsEntries.Letters().Count + 1; // letters + confirm
        if (m_nav.SelectedIndex < count - 1)
        {
            // A letter: stamp it into the active slot and advance.
            char letter = OptionsEntries.Letters()[m_nav.SelectedIndex][0];
            if (m_slot < 3)
            {
                m_slots[m_slot] = letter;
                m_slot++;
                RefreshSlots();
            }
        }
        else if (m_slot >= 3)
        {
            // CONFIRM (armed once all three slots are stamped).
            string initials = new string(m_slots);
            Close();
            Confirmed?.Invoke(initials);
        }
    }

    /// <summary>Opens the pad (resets the slots to the given initials' prefix).</summary>
    public void Open(string initials = null)
    {
        for (int i = 0; i < 3; i++)
        {
            m_slots[i] = initials != null && i < initials.Length
                ? CourseRecord.SanitizeInitials(initials)[i]
                : 'A';
        }
        m_slot = 0;
        RefreshSlots();
        if (m_overlay != null)
        {
            m_overlay.gameObject.SetActive(true);
        }
        if (m_nav != null)
        {
            m_nav.ItemCount = OptionsEntries.Letters().Count + 1;
            m_nav.SetSelectedIndex(0);
        }
    }

    /// <summary>Closes the pad without confirming.</summary>
    public void Close()
    {
        if (m_overlay != null)
        {
            m_overlay.gameObject.SetActive(false);
        }
    }

    private void RefreshSlots()
    {
        if (m_slotsText != null)
        {
            string shown = new string(m_slots);
            // Dim the not-yet-stamped slots by showing them as underscores.
            char[] display = shown.ToCharArray();
            for (int i = m_slot; i < 3; i++)
            {
                display[i] = '_';
            }
            m_slotsText.text = new string(display);
        }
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

    private void BuildOverlay(string title)
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("InitialsEntryMenu: no Canvas in parents; pad not built.");
            return;
        }

        GameObject overlay = new GameObject("InitialsPadOverlay");
        overlay.transform.SetParent(canvas.transform, false);
        RectTransform rect = overlay.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        m_overlay = rect;

        Image dim = overlay.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.8f);

        RectTransform content = new GameObject("Content").AddComponent<RectTransform>();
        content.SetParent(overlay.transform, false);
        content.anchorMin = new Vector2(0.5f, 0.5f);
        content.anchorMax = new Vector2(0.5f, 0.5f);
        content.sizeDelta = new Vector2(760f, 640f);

        CreateTextIn(content, "Title", title ?? "ENTER INITIALS", 40, TextWhite,
            new Vector2(0.5f, 0.94f), TextAnchor.MiddleCenter);
        m_slotsText = CreateTextIn(content, "Slots", "___", 56, AccentLime,
            new Vector2(0.5f, 0.84f), TextAnchor.MiddleCenter);
        CreateTextIn(content, "Hints", "(A) LETTER    (B) CANCEL", 22, DimWhite,
            new Vector2(0.5f, 0.04f), TextAnchor.MiddleCenter);

        // Letters in two columns of 13 so the pad fits the screen.
        IReadOnlyList<string> letters = OptionsEntries.Letters();
        for (int i = 0; i < letters.Count; i++)
        {
            int column = i / 13;
            int row = i % 13;
            float x = column == 0 ? 0.32f : 0.68f;
            float y = 0.72f - row * 0.062f;
            m_entryTexts.Add(CreateTextIn(content, "Letter" + letters[i],
                letters[i], 30, TextWhite, new Vector2(x, y), TextAnchor.MiddleCenter));
        }
        // Confirm entry sits after the letters in navigation order: MenuNav
        // walks indices 0..count-1, so the confirm text occupies the last slot
        // (bottom of the right column) and the letters keep their grid order.
        m_entryTexts.Add(CreateTextIn(content, "Confirm", m_confirmLabel, 30, TextWhite,
            new Vector2(0.5f, 0.09f), TextAnchor.MiddleCenter));

        overlay.SetActive(false);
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
/// The options screen (game-shell spec "Options screen"): six entries with the
/// current values visible, plus the sub-flows for name change, records, wave
/// conditions, sound, erasing course records and save/load. Owns its overlay,
/// MenuNav and input source on its own GameObject; MenuController opens it
/// from the main menu's OPTIONS entry and reacts to <see cref="Closed"/>.
/// </summary>
public class OptionsMenu : MonoBehaviour
{
    private static readonly Color AccentLime = new Color(0.714f, 0.898f, 0.165f);
    private static readonly Color TextWhite = new Color(0.910f, 1.000f, 1.000f);
    private static readonly Color DimWhite = new Color(0.750f, 0.800f, 0.800f);

    private enum Screen { Main, Records, WaveConditions, Orientation, Sound, EraseCourse, EraseConfirm, SaveLoad }

    private MenuNav m_nav;
    private InputSystemSource m_source;
    private RectTransform m_overlay;
    private RectTransform m_content;
    private readonly List<Text> m_entryTexts = new List<Text>();
    private Text m_statusText;
    private Screen m_screen = Screen.Main;
    private int m_eraseTarget = -1; // index into the erase list, -1 = none
    private bool m_prevSubmit;
    private bool m_prevCancel;

    private OptionsStore m_options;
    private RecordStore m_records;
    private GameOptions m_current;
    private string m_statusMessage = string.Empty;

    /// <summary>Fires when the screen closes (B on the main list); the caller
    /// restores the menu underneath.</summary>
    public event Action Closed;

    /// <summary>True while the options overlay is open.</summary>
    public bool IsOpen => m_overlay != null && m_overlay.gameObject.activeSelf;

    /// <summary>Builds the overlay (hidden) and loads the persisted options.
    /// Call once after AddComponent, parented under a Canvas.</summary>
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

        m_options = new OptionsStore(GameSave.Instance);
        m_records = new RecordStore(GameSave.Instance);
        m_current = m_options.Load();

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
        if (m_source == null || !IsOpen)
        {
            return;
        }

        bool submit = m_source.Submit && !m_prevSubmit;
        m_prevSubmit = m_source.Submit;
        bool cancel = m_source.Cancel && !m_prevCancel;
        m_prevCancel = m_source.Cancel;

        if (submit && m_nav != null && m_nav.SelectedIndex >= 0)
        {
            OnSubmit(m_nav.SelectedIndex);
        }
        if (cancel)
        {
            OnCancel();
        }
    }

    /// <summary>Opens the overlay on the main six-entry list.</summary>
    public void Open()
    {
        m_current = m_options.Load(); // pick up changes made elsewhere
        ShowScreen(Screen.Main);
        if (m_overlay != null)
        {
            m_overlay.gameObject.SetActive(true);
        }
    }

    /// <summary>Closes the overlay and raises <see cref="Closed"/>.</summary>
    public void Close()
    {
        if (m_overlay != null)
        {
            m_overlay.gameObject.SetActive(false);
        }
        Closed?.Invoke();
    }

    private void OnSubmit(int index)
    {
        switch (m_screen)
        {
            case Screen.Main:
                switch (index)
                {
                    case 0: OpenNameChange(); break;
                    case 1: ShowScreen(Screen.Records); break;
                    case 2: ShowScreen(Screen.WaveConditions); break;
                    case 3: ShowScreen(Screen.Orientation); break;
                    case 4: ShowScreen(Screen.Sound); break;
                    case 5: ShowScreen(Screen.EraseCourse); break;
                    case 6: ShowScreen(Screen.SaveLoad); break;
                }
                break;

            case Screen.WaveConditions:
                // CALM / NORMAL / WILD — selecting saves immediately.
                m_current.WaveCondition = (WaveCondition)index;
                m_options.Save(m_current);
                ApplyWaveConditionToScene(m_current.WaveCondition);
                m_statusMessage = "WAVES: " + m_current.WaveCondition.ToString().ToUpperInvariant();
                ShowScreen(Screen.Main);
                break;

            case Screen.Orientation:
                // STANDARD / MIRRORED / REVERSED / MIRRORED REVERSED (task
                // 6.9): selecting saves immediately, same pattern as the wave
                // conditions. Time Trials / 2P VS run the chosen orientation;
                // the Expert circuit always runs Reversed regardless
                // (ChampionshipCircuit.VariantFor).
                m_current.CourseOrientation = (CourseVariant)index;
                m_options.Save(m_current);
                m_statusMessage = "ORIENTATION: "
                    + OptionsEntries.OrientationLabels()[index];
                ShowScreen(Screen.Main);
                break;

            case Screen.Sound:
                if (index < 3)
                {
                    m_current.OutputMode = (SoundOutputMode)index;
                }
                else
                {
                    // BGM entry: selecting it flips the flag (label shows the
                    // current state).
                    m_current.BgmEnabled = !m_current.BgmEnabled;
                }
                m_options.Save(m_current);
                ShowScreen(Screen.Main);
                break;

            case Screen.EraseCourse:
                m_eraseTarget = index;
                ShowScreen(Screen.EraseConfirm);
                break;

            case Screen.EraseConfirm:
                if (index == 0) // YES — spec scenario "Erase records"
                {
                    if (m_eraseTarget == 0)
                    {
                        m_records.EraseAll();
                        m_statusMessage = "ALL RECORDS ERASED";
                    }
                    else
                    {
                        string courseId = EraseList()[m_eraseTarget - 1];
                        m_records.EraseCourse(courseId);
                        m_statusMessage = CourseLibrary.DisplayName(courseId).ToUpperInvariant()
                            + " ERASED";
                    }
                    m_eraseTarget = -1;
                    ShowScreen(Screen.Main);
                }
                else // NO
                {
                    m_eraseTarget = -1;
                    ShowScreen(Screen.EraseCourse);
                }
                break;

            case Screen.SaveLoad:
                if (index == 0)
                {
                    // Explicit save: options are stored per change already;
                    // this rewrites them and confirms the save file is fresh.
                    m_options.Save(m_current);
                    m_statusMessage = "DATA SAVED";
                }
                else
                {
                    m_current = m_options.Load();
                    m_statusMessage = "DATA LOADED";
                }
                ShowScreen(Screen.Main);
                break;
        }
    }

    private void OnCancel()
    {
        switch (m_screen)
        {
            case Screen.Main:
                Close();
                break;
            case Screen.Records:
            case Screen.WaveConditions:
            case Screen.Orientation:
            case Screen.Sound:
            case Screen.EraseCourse:
            case Screen.EraseConfirm:
            case Screen.SaveLoad:
                ShowScreen(Screen.Main);
                break;
        }
    }

    /// <summary>Opens the shared gamepad initials pad for "Name Change"; the
    /// confirmed initials are saved into the options.</summary>
    private void OpenNameChange()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            return;
        }

        GameObject padGo = new GameObject("NameChangePad");
        padGo.transform.SetParent(canvas.transform, false);
        InitialsEntryMenu pad = padGo.AddComponent<InitialsEntryMenu>();
        pad.Initialize(NameChangeAsset, "NAME CHANGE", "DONE");
        pad.Confirmed += initials =>
        {
            m_current.Initials = CourseRecord.SanitizeInitials(initials);
            m_options.Save(m_current);
            m_statusMessage = "NAME: " + m_current.Initials;
            Destroy(padGo);
        };
        pad.Cancelled += () => Destroy(padGo);
        pad.Open(m_current.Initials);
    }

    /// <summary>The action asset the name-change pad uses (set by MenuController
    /// before Open; the options screen itself already holds one).</summary>
    public InputActionAsset NameChangeAsset { get; set; }

    private void ShowScreen(Screen screen)
    {
        m_screen = screen;
        RebuildContent();
    }

    // --- Content construction ------------------------------------------------

    private void BuildOverlay()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("OptionsMenu: no Canvas in parents; options not built.");
            return;
        }

        GameObject overlay = new GameObject("OptionsOverlay");
        overlay.transform.SetParent(canvas.transform, false);
        RectTransform rect = overlay.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        m_overlay = rect;

        Image dim = overlay.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.78f);

        m_content = new GameObject("Content").AddComponent<RectTransform>();
        m_content.SetParent(overlay.transform, false);
        m_content.anchorMin = Vector2.zero;
        m_content.anchorMax = Vector2.one;
        m_content.offsetMin = Vector2.zero;
        m_content.offsetMax = Vector2.zero;

        overlay.SetActive(false);
    }

    private void RebuildContent()
    {
        if (m_content == null)
        {
            return;
        }
        foreach (Transform child in m_content)
        {
            Destroy(child.gameObject);
        }
        m_entryTexts.Clear();
        m_nav.ItemCount = 0;
        m_statusText = null;

        switch (m_screen)
        {
            case Screen.Main:
                CreateTextIn("TitleBar", "OPTIONS", 44, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                // Spec scenario "Open options": current values are visible.
                m_statusText = CreateTextIn("Status", StatusLine(), 24, DimWhite,
                    new Vector2(0.5f, 0.85f), TextAnchor.MiddleCenter);
                AddEntries(OptionsEntries.Labels, 0.62f, 0.36f, 34);
                CreateTextIn("Hints", "(A) ENTER    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);
                break;

            case Screen.Records:
                CreateTextIn("TitleBar", "SEE RECORDS", 44, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                AddEntries(RecordLabels(), 0.55f, 0.6f, 26);
                CreateTextIn("Hints", "(B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);
                break;

            case Screen.WaveConditions:
                CreateTextIn("TitleBar", "WAVE CONDITIONS", 44, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                AddEntries(new[] { "CALM", "NORMAL (RANKED)", "WILD" },
                    0.6f, 0.3f, 36);
                CreateTextIn("Hints", "(A) SELECT    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);
                break;

            case Screen.Orientation:
                // Task 6.9: the 4-variant orientation selector (design.md
                // Decision 11). The selected entry is marked so the current
                // value is visible, same as the status line on the main list.
                CreateTextIn("TitleBar", "COURSE ORIENTATION", 44, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                CreateTextIn("Subtitle",
                    "TIME TRIALS / 2P VS — EXPERT RUNS REVERSED", 22, DimWhite,
                    new Vector2(0.5f, 0.85f), TextAnchor.MiddleCenter);
                IReadOnlyList<string> orientationLabels = OptionsEntries.OrientationLabels();
                List<string> orientationEntries = new List<string>(orientationLabels.Count);
                for (int i = 0; i < orientationLabels.Count; i++)
                {
                    orientationEntries.Add(
                        (CourseVariant)i == m_current.CourseOrientation
                            ? orientationLabels[i] + "  *"
                            : orientationLabels[i]);
                }
                AddEntries(orientationEntries, 0.55f, 0.42f, 34);
                CreateTextIn("Hints", "(A) SELECT    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);
                break;

            case Screen.Sound:
                CreateTextIn("TitleBar", "SOUND", 44, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                AddEntries(new[]
                {
                    "OUTPUT: STEREO",
                    "OUTPUT: MONO",
                    "OUTPUT: HEADPHONES",
                    "BGM: " + (m_current.BgmEnabled ? "ON" : "OFF"),
                }, 0.58f, 0.42f, 32);
                CreateTextIn("Hints", "(A) SELECT    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);
                break;

            case Screen.EraseCourse:
                CreateTextIn("TitleBar", "ERASE COURSE RECORDS", 44, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                List<string> eraseLabels = new List<string> { "ALL COURSES" };
                foreach (string courseId in RecordStore.KnownCourseIds())
                {
                    eraseLabels.Add(CourseLibrary.DisplayName(courseId).ToUpperInvariant());
                }
                AddEntries(eraseLabels, 0.55f, 0.62f, 26);
                CreateTextIn("Hints", "(A) ERASE    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);
                break;

            case Screen.EraseConfirm:
                string target = m_eraseTarget == 0
                    ? "ALL COURSES"
                    : CourseLibrary.DisplayName(EraseList()[m_eraseTarget - 1]).ToUpperInvariant();
                CreateTextIn("TitleBar", "ERASE " + target + "?", 40, TextWhite,
                    new Vector2(0.5f, 0.7f), TextAnchor.MiddleCenter);
                AddEntries(new[] { "YES", "NO" }, 0.45f, 0.16f, 36);
                CreateTextIn("Hints", "(A) CONFIRM    (B) CANCEL", 22, DimWhite,
                    new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);
                break;

            case Screen.SaveLoad:
                CreateTextIn("TitleBar", "SAVE AND LOAD", 44, TextWhite,
                    new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
                AddEntries(new[] { "SAVE GAME DATA", "LOAD GAME DATA" },
                    0.6f, 0.2f, 36);
                CreateTextIn("Hints", "(A) ENTER    (B) GO BACK", 22, DimWhite,
                    new Vector2(0.5f, 0.05f), TextAnchor.MiddleCenter);
                break;
        }

        if (m_statusText != null && !string.IsNullOrEmpty(m_statusMessage))
        {
            m_statusText.text = m_statusMessage;
            m_statusMessage = string.Empty;
        }
    }

    private string StatusLine()
    {
        return "NAME: " + m_current.Initials +
               "    WAVES: " + m_current.WaveCondition.ToString().ToUpperInvariant() +
               "    ORIENTATION: " + OptionsEntries.OrientationLabels()[(int)m_current.CourseOrientation] +
               "    SOUND: " + m_current.OutputMode.ToString().ToUpperInvariant() +
               "  BGM: " + (m_current.BgmEnabled ? "ON" : "OFF");
    }

    /// <summary>The course ids behind the erase list (without the ALL entry).</summary>
    private static IReadOnlyList<string> EraseList()
    {
        return RecordStore.KnownCourseIds();
    }

    private IReadOnlyList<string> RecordLabels()
    {
        List<string> labels = new List<string>();
        IReadOnlyList<CourseRecord> records = m_records.All();
        if (records.Count == 0)
        {
            labels.Add("NO RECORDS YET");
            return labels;
        }
        foreach (CourseRecord record in records)
        {
            labels.Add(FormatRecord(record));
        }
        return labels;
    }

    private static string FormatRecord(CourseRecord record)
    {
        string course = CourseLibrary.DisplayName(record.CourseId).ToUpperInvariant();
        string time = (record.BestTimeMillis / 1000d).ToString("0.000",
            System.Globalization.CultureInfo.InvariantCulture);
        // Task 6.9: records are keyed by (courseId, orientation) — non-Standard
        // variants carry their orientation label so the per-orientation records
        // stay distinguishable on the SEE RECORDS screen.
        string orientation = record.Variant == CourseVariant.Standard
            ? string.Empty
            : "  [" + OptionsEntries.OrientationLabels()[(int)record.Variant] + "]";
        return course + "  " + time + "  " + record.Marker + "  " + record.Initials
            + orientation;
    }

    private void AddEntries(IReadOnlyList<string> labels, float centerY, float span, float size)
    {
        for (int i = 0; i < labels.Count; i++)
        {
            float t = labels.Count == 1 ? 0.5f : (float)i / (labels.Count - 1);
            float y = centerY + span * (0.5f - t);
            m_entryTexts.Add(CreateTextIn(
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
        for (int i = 0; i < m_entryTexts.Count; i++)
        {
            if (m_entryTexts[i] != null)
            {
                m_entryTexts[i].color = i == index ? AccentLime : TextWhite;
            }
        }
    }

    /// <summary>Applies the chosen wave condition to the shared WaveSettings
    /// asset(s) loaded in this scene (design.md Decision 4 coupling); the
    /// water mesh and the CPU sample keep sharing one parameter set. Headless
    /// callers simply never reach here.</summary>
    private static void ApplyWaveConditionToScene(WaveCondition condition)
    {
        WaveSettings[] settings = Resources.FindObjectsOfTypeAll<WaveSettings>();
        foreach (WaveSettings asset in settings)
        {
            WaveConditions.Apply(condition, asset);
        }
    }

    private Text CreateTextIn(string name, string content, float size,
        Color color, Vector2 anchoredPosition, TextAnchor anchor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(m_content, false);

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
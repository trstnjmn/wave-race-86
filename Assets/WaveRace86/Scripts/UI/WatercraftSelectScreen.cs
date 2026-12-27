using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WaveRace86; // RiderDefinition, TuningPreset, MenuTheme
using Object = UnityEngine.Object;

// Wave Race 86 — styled Watercraft Select screen (OpenSpec task 6.7).
//
// Binding from openspec/changes/build-wave-race-86/specs/menu-visual-design/
// spec.md "Watercraft Select layout": green title bar reading WATERCRAFT
// SELECT with (A) ENTER / (B) GO BACK hints (plus the LB/RB tab hint the
// "Visible controller hints" requirement demands on tabbed screens), 4 black
// watercraft thumbnails (selected tile gets the green border + 1P marker), a
// WATERCRAFT SETTINGS panel with NORMAL/CUSTOM tabs and three sliders
// (HANDLING LIGHT↔HEAVY, ENGINE DASH↔TOP END, GRIP LOOSE↔TIGHT as gradient
// bars with a yellow marker) and a large cyan rider-preview panel with the
// rider name; plus the mottled purple backdrop and the shared plate/
// typography language (design/menu-style.md Screen 2).
//
// The NORMAL/CUSTOM contract comes from research-log 6.7 (WR64 manual:
// NORMAL = standard settings, CUSTOM = your own adjustments) and is logged in
// design/assumptions-log.md task 6.7: sliders stay visible but locked at the
// neutral marker and dimmed under NORMAL; switching to CUSTOM unlocks them;
// switching back to NORMAL resets the axes to neutral.
//
// Look only — MenuController owns the flow and focus: it registers the four
// tiles (NORMAL) or the three sliders (CUSTOM) as MenuNav items, mirrors the
// nav index through SetSelectedTile/SetSliderFocus and reads the confirmed
// tuning through Preset. The 6.6 prefabs (Assets/WaveRace86/UI/) and sprites
// (Art/UI/Sprites/) are wired by Editor/SceneBuilder; every element has a
// code fallback so the screen still builds when a reference is missing
// (headless self-tests build it without assets).

/// <summary>
/// The Watercraft Select screen: four rider/craft thumbnails, the NORMAL/
/// CUSTOM tuning tabs with three gauge rows and the cyan rider preview.
/// Builds its uGUI in code from the wired prefabs (plain uGUI per
/// design.md Decision 10); headless-safe (no Canvas required).
/// </summary>
public class WatercraftSelectScreen
{
    /// <summary>Marker travel fixed by the TuningSlider prefab (x −160..160);
    /// the three TuningPreset axes (0..1) map linearly onto it
    /// (assumptions-log 6.7 fix 2).</summary>
    private const float MarkerMinX = -160f;
    private const float MarkerMaxX = 160f;

    /// <summary>Number of tuning gauge rows (MenuController registers them as
    /// the CUSTOM tab's focusables).</summary>
    public const int SliderCount = 3;

    // --- wired references (SceneBuilder assigns; null → code fallback) ------

    public MenuTheme Theme;
    public GameObject TitleBarPrefab;
    public GameObject TuningSliderPrefab;
    public GameObject ThumbnailTilePrefab;
    public Sprite BackdropSprite;
    public Sprite PreviewPlateSprite;
    public Sprite SliderTrackSprite;
    public Sprite SliderMarkerSprite;

    // --- built state ----------------------------------------------------------

    private RectTransform m_root;
    private RectTransform m_parent;
    private readonly IReadOnlyList<RiderDefinition> m_riders;
    private readonly List<GameObject> m_tiles = new List<GameObject>();
    private readonly List<SliderRow> m_rows = new List<SliderRow>();
    private TuningPreset m_preset = TuningPreset.Normal;
    private int m_selectedTile;
    private int m_focusedSlider;
    private CanvasGroup m_sliderGroup;
    private Text m_tabNormalLabel;
    private Text m_tabCustomLabel;
    private Text m_previewName;
    private MenuTheme m_theme;

    /// <summary>One gauge row: the setting label, its min/max tags and the
    /// marker RectTransform, plus the TuningPreset axis it drives.</summary>
    private sealed class SliderRow
    {
        public Text Label;
        public Text MinTag;
        public Text MaxTag;
        public RectTransform Marker;
        public Func<TuningPreset, float> Get;
        public Action<TuningPreset, float> Set;
    }

    /// <summary>The live tuning being edited (NORMAL preset until CUSTOM).</summary>
    public TuningPreset Preset => m_preset;

    /// <summary>True while the CUSTOM tab is active.</summary>
    public bool IsCustom => m_preset.IsCustom;

    /// <summary>Seeds the live tuning (the watercraft's saved preset from
    /// TuningStore); markers, tab highlight and lock state refresh. Null is
    /// ignored.</summary>
    public void SetPreset(TuningPreset preset)
    {
        if (preset == null)
        {
            return;
        }
        m_preset = preset;
        ApplyTabVisuals();
    }

    /// <summary>The highlighted watercraft tile (0..3).</summary>
    public int SelectedTile => m_selectedTile;

    /// <summary>The focused gauge row under CUSTOM (0..2).</summary>
    public int FocusedSlider => m_focusedSlider;

    /// <summary>The screen root (under the given parent).</summary>
    public RectTransform Root => m_root;

    private MenuTheme T
    {
        get
        {
            if (m_theme == null)
            {
                m_theme = Theme != null ? Theme : ScriptableObject.CreateInstance<MenuTheme>();
            }
            return m_theme;
        }
    }

    /// <param name="parent">Screen root to build under (MenuController's
    /// m_screenRoot).</param>
    /// <param name="riders">The four-rider roster (thumbnail + preview order).</param>
    /// <param name="selectedTile">Initially highlighted tile.</param>
    public WatercraftSelectScreen(RectTransform parent,
        IReadOnlyList<RiderDefinition> riders, int selectedTile)
    {
        m_parent = parent;
        m_riders = riders ?? RiderDefinition.DefaultRoster;
        m_selectedTile = Mathf.Clamp(selectedTile, 0, Mathf.Max(0, m_riders.Count - 1));
    }

    /// <summary>
    /// Builds the uGUI tree. Call after assigning the wired references
    /// (SceneBuilder/MenuController assign them between construction and
    /// build; headless tests build without assets via the code fallbacks).
    /// </summary>
    public void Build()
    {
        m_root = new GameObject("WatercraftSelectScreen").AddComponent<RectTransform>();
        m_root.SetParent(m_parent, false);
        Stretch(m_root);

        BuildBackdrop();
        BuildTitleBar();
        BuildTiles();
        BuildSettingsPanel();
        BuildPreviewPanel();
        ApplyTabVisuals();
        SetSelectedTile(m_selectedTile);
    }

    // --- construction ---------------------------------------------------------

    private void BuildBackdrop()
    {
        // Mottled purple submenu backdrop (menu-style.md "Submenu backdrop");
        // fallback: flat theme purple when the sprite is not wired.
        GameObject go = new GameObject("Backdrop", typeof(RectTransform));
        go.transform.SetParent(m_root, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        Stretch(rt);
        Image img = go.AddComponent<Image>();
        img.sprite = BackdropSprite;
        img.type = BackdropSprite != null ? Image.Type.Sliced : Image.Type.Simple;
        img.color = BackdropSprite != null ? Color.white : T.BackdropPurple;
        img.raycastTarget = false;
    }

    private void BuildTitleBar()
    {
        if (TitleBarPrefab != null)
        {
            GameObject bar = Object.Instantiate(TitleBarPrefab, m_root);
            // Object.Instantiate on a prefab asset appends "(Clone)"; the
            // screen's lookup convention (and the self-test) expects the
            // clean prefab root name.
            bar.name = "TitleBar";
            RectTransform rt = bar.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -18f);
            rt.sizeDelta = new Vector2(880f, 72f);
            SetText(bar.transform.Find("Title"), "WATERCRAFT SELECT", 36, T.BorderWhite);
            SetText(bar.transform.Find("Hints"),
                "(A) ENTER    (B) GO BACK    LB/RB TUNING", 20, Dim(T.BorderWhite));
            return;
        }

        // Fallback title: plain plate-less text (self-test / missing assets).
        Color dim = Dim(T.BorderWhite);
        CreateText(m_root, "TitleBar", "WATERCRAFT SELECT", 40, T.BorderWhite,
            new Vector2(0.5f, 0.92f), TextAnchor.MiddleCenter);
        CreateText(m_root, "Hints", "(A) ENTER    (B) GO BACK    LB/RB TUNING", 22, dim,
            new Vector2(0.5f, 0.86f), TextAnchor.MiddleCenter);
    }

    private void BuildTiles()
    {
        // One row of four black thumbnails, centered at y ≈ 0.20 (menu-style
        // Screen 2: thumbnails under the settings/preview panels).
        float spacing = 128f;
        int count = m_riders.Count;
        for (int i = 0; i < count; i++)
        {
            GameObject tile;
            if (ThumbnailTilePrefab != null)
            {
                tile = Object.Instantiate(ThumbnailTilePrefab, m_root);
            }
            else
            {
                tile = new GameObject("ThumbnailTile", typeof(RectTransform));
                tile.transform.SetParent(m_root, false);
                Image img = tile.AddComponent<Image>();
                img.color = new Color(16f / 255f, 16f / 255f, 19f / 255f, 1f);
                RectTransform rt = tile.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(96f, 96f);
            }

            RectTransform tileRt = tile.GetComponent<RectTransform>();
            tileRt.anchorMin = tileRt.anchorMax = new Vector2(0.5f, 0.5f);
            tileRt.sizeDelta = new Vector2(96f, 96f);
            tileRt.anchoredPosition = new Vector2(
                (i - (count - 1) * 0.5f) * spacing, -236f);
            tile.name = "Tile" + i;
            m_tiles.Add(tile);
        }
    }

    private void BuildSettingsPanel()
    {
        // Left panel "WATERCRAFT SETTINGS" (menu-style Screen 2): tab row +
        // three gauge rows. Dark-teal plate, white border via the plate sprite
        // language; fallback: flat PlateDark with 85% alpha.
        GameObject panel = new GameObject("SettingsPanel", typeof(RectTransform));
        panel.transform.SetParent(m_root, false);
        RectTransform panelRt = panel.GetComponent<RectTransform>();
        panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.27f, 0.55f);
        panelRt.sizeDelta = new Vector2(440f, 380f);
        Image panelImg = panel.AddComponent<Image>();
        panelImg.color = new Color(T.PlateDark.r, T.PlateDark.g, T.PlateDark.b, 0.85f);
        panelImg.raycastTarget = false;

        CreateTextIn(panelRt, "PanelTitle", "WATERCRAFT SETTINGS", 26, T.BorderWhite,
            new Vector2(0.5f, 1f), new Vector2(0f, -26f), TextAnchor.MiddleCenter);

        // Tab row NORMAL / CUSTOM (LB/RB switches; spec "Switch tabs" focuses
        // the first selectable entry — MenuController sets slider focus 0).
        m_tabNormalLabel = CreateTextIn(panelRt, "TabNormal", "NORMAL", 24, T.AccentLime,
            new Vector2(0.5f, 1f), new Vector2(-90f, -64f), TextAnchor.MiddleCenter);
        m_tabCustomLabel = CreateTextIn(panelRt, "TabCustom", "CUSTOM", 24, Dim(T.BorderWhite),
            new Vector2(0.5f, 1f), new Vector2(90f, -64f), TextAnchor.MiddleCenter);

        // The three gauge rows live in one CanvasGroup so NORMAL can dim +
        // lock them (assumptions-log 6.7 fix 3).
        GameObject sliderHost = new GameObject("Sliders", typeof(RectTransform));
        sliderHost.transform.SetParent(panelRt, false);
        RectTransform hostRt = sliderHost.GetComponent<RectTransform>();
        Stretch(hostRt);
        m_sliderGroup = sliderHost.AddComponent<CanvasGroup>();
        m_sliderGroup.interactable = false;
        m_sliderGroup.blocksRaycasts = false;

        AddSliderRow(hostRt, 0, "HANDLING", "LIGHT", "HEAVY",
            p => p.HandlingLightHeavy, (p, v) => p.HandlingLightHeavy = v);
        AddSliderRow(hostRt, 1, "ENGINE", "DASH", "TOP END",
            p => p.EngineDashTopEnd, (p, v) => p.EngineDashTopEnd = v);
        AddSliderRow(hostRt, 2, "GRIP", "LOOSE", "TIGHT",
            p => p.GripLooseTight, (p, v) => p.GripLooseTight = v);
    }

    private void AddSliderRow(RectTransform parent, int index, string label,
        string minTag, string maxTag, Func<TuningPreset, float> get,
        Action<TuningPreset, float> set)
    {
        SliderRow row = new SliderRow { Get = get, Set = set };
        float y = -124f - index * 84f;

        if (TuningSliderPrefab != null)
        {
            GameObject slider = Object.Instantiate(TuningSliderPrefab, parent);
            RectTransform rt = slider.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(400f, 64f);
            rt.anchoredPosition = new Vector2(0f, y);
            row.Label = EnsureText(slider.transform.Find("Label"), label, 20, T.BorderWhite);
            row.MinTag = EnsureText(slider.transform.Find("MinTag"), minTag, 14, Dim(T.BorderWhite));
            row.MaxTag = EnsureText(slider.transform.Find("MaxTag"), maxTag, 14, Dim(T.BorderWhite));
            Transform markerTf = slider.transform.Find("Marker");
            row.Marker = markerTf != null ? markerTf.GetComponent<RectTransform>() : null;
            if (row.Marker != null)
            {
                row.Marker.sizeDelta = new Vector2(18f, 26f);
            }
        }
        else
        {
            // Fallback row: label + gradient track + yellow marker + tags.
            row.Label = CreateTextIn(parent, "Label" + index, label, 20, T.BorderWhite,
                new Vector2(0.5f, 1f), new Vector2(0f, y + 12f), TextAnchor.MiddleCenter);
            GameObject track = new GameObject("Track", typeof(RectTransform));
            track.transform.SetParent(parent, false);
            RectTransform trackRt = track.GetComponent<RectTransform>();
            trackRt.anchorMin = trackRt.anchorMax = new Vector2(0.5f, 1f);
            trackRt.sizeDelta = new Vector2(320f, 14f);
            trackRt.anchoredPosition = new Vector2(0f, y - 8f);
            Image trackImg = track.AddComponent<Image>();
            trackImg.sprite = SliderTrackSprite;
            trackImg.type = SliderTrackSprite != null
                ? Image.Type.Sliced : Image.Type.Simple;
            trackImg.color = SliderTrackSprite != null
                ? Color.white : T.SliderYellow;
            trackImg.raycastTarget = false;

            GameObject marker = new GameObject("Marker", typeof(RectTransform));
            marker.transform.SetParent(parent, false);
            RectTransform markerRt = marker.GetComponent<RectTransform>();
            markerRt.anchorMin = markerRt.anchorMax = new Vector2(0.5f, 1f);
            markerRt.sizeDelta = new Vector2(18f, 26f);
            markerRt.anchoredPosition = new Vector2(0f, y - 8f);
            Image markerImg = marker.AddComponent<Image>();
            markerImg.sprite = SliderMarkerSprite;
            markerImg.color = SliderMarkerSprite != null
                ? Color.white : T.SliderYellow;
            markerImg.raycastTarget = false;
            row.Marker = markerRt;

            row.MinTag = CreateTextIn(parent, "MinTag" + index, minTag, 14,
                Dim(T.BorderWhite), new Vector2(0f, 1f), new Vector2(30f, y - 30f),
                TextAnchor.MiddleLeft);
            row.MaxTag = CreateTextIn(parent, "MaxTag" + index, maxTag, 14,
                Dim(T.BorderWhite), new Vector2(1f, 1f), new Vector2(-30f, y - 30f),
                TextAnchor.MiddleRight);
        }

        m_rows.Add(row);
        UpdateMarker(row);
    }

    private void BuildPreviewPanel()
    {
        // Right panel: large cyan gradient preview with the rider name in
        // white at the bottom (2D derivation — assumptions-log 6.7 fix 6).
        GameObject preview = new GameObject("PreviewPanel", typeof(RectTransform));
        preview.transform.SetParent(m_root, false);
        RectTransform rt = preview.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.73f, 0.55f);
        rt.sizeDelta = new Vector2(460f, 380f);
        Image img = preview.AddComponent<Image>();
        img.sprite = PreviewPlateSprite;
        img.type = PreviewPlateSprite != null
            ? Image.Type.Sliced : Image.Type.Simple;
        img.color = PreviewPlateSprite != null
            ? Color.white : T.PreviewCyanTop;
        img.raycastTarget = false;

        // White ground/spray strip along the bottom (menu-style "Preview
        // panels": cyan gradient with a white ground/spray effect).
        GameObject spray = new GameObject("Spray", typeof(RectTransform));
        spray.transform.SetParent(rt, false);
        RectTransform sprayRt = spray.GetComponent<RectTransform>();
        sprayRt.anchorMin = new Vector2(0f, 0f);
        sprayRt.anchorMax = new Vector2(1f, 0f);
        sprayRt.pivot = new Vector2(0.5f, 0f);
        sprayRt.sizeDelta = new Vector2(-24f, 42f);
        sprayRt.anchoredPosition = new Vector2(0f, 14f);
        Image sprayImg = spray.AddComponent<Image>();
        sprayImg.color = new Color(1f, 1f, 1f, 0.75f);
        sprayImg.raycastTarget = false;

        m_previewName = CreateTextIn(rt, "RiderName", "", 34, Color.white,
            new Vector2(0.5f, 0f), new Vector2(0f, 22f), TextAnchor.MiddleCenter);
    }

    // --- public state API (MenuController + self-tests) ----------------------

    /// <summary>Applies the tab state: NORMAL locks + dims the gauges at the
    /// neutral marker, CUSTOM unlocks them; switching back to NORMAL resets
    /// the axes (assumptions-log 6.7 fix 3).</summary>
    public void SetTab(bool custom)
    {
        bool target = custom;
        if (m_preset.IsCustom == target)
        {
            return;
        }

        m_preset.Mode = target ? TuningPresetMode.Custom : TuningPresetMode.Normal;
        if (!target)
        {
            // "Normal Settings of the bikes are standard" (WR64 manual).
            m_preset.HandlingLightHeavy = 0.5f;
            m_preset.EngineDashTopEnd = 0.5f;
            m_preset.GripLooseTight = 0.5f;
        }
        ApplyTabVisuals();
    }

    /// <summary>Moves the highlighted tile (green frame + 1P marker) and the
    /// preview rider name. No-op outside [0, rider count).</summary>
    public void SetSelectedTile(int index)
    {
        if (m_riders.Count == 0)
        {
            return;
        }
        m_selectedTile = Mathf.Clamp(index, 0, m_riders.Count - 1);

        for (int i = 0; i < m_tiles.Count; i++)
        {
            GameObject tile = m_tiles[i];
            if (tile == null)
            {
                continue;
            }
            bool selected = i == m_selectedTile;
            Transform frame = tile.transform.Find("SelectedFrame");
            if (frame != null)
            {
                frame.gameObject.SetActive(selected);
            }
            Transform badge = tile.transform.Find("Badge1P");
            if (badge != null)
            {
                badge.gameObject.SetActive(selected);
            }
        }

        if (m_previewName != null)
        {
            RiderDefinition rider = m_riders[m_selectedTile];
            m_previewName.text = rider != null
                ? rider.DisplayName.ToUpperInvariant()
                : "RIDER";
        }
    }

    /// <summary>Points the gauge focus at <paramref name="index"/> (CUSTOM
    /// tab only; MenuNav's slider list steps through 0..2).</summary>
    public void SetSliderFocus(int index)
    {
        if (!IsCustom || m_rows.Count == 0)
        {
            return;
        }
        m_focusedSlider = Mathf.Clamp(index, 0, m_rows.Count - 1);
        ApplyTabVisuals();
    }

    /// <summary>Nudges the focused gauge by <paramref name="delta"/> (clamped
    /// 0..1) and moves its yellow marker. CUSTOM tab only.</summary>
    public void AdjustFocusedSlider(float delta)
    {
        if (!IsCustom || m_rows.Count == 0)
        {
            return;
        }
        SliderRow row = m_rows[m_focusedSlider];
        row.Set(m_preset, Mathf.Clamp01(row.Get(m_preset) + delta));
        UpdateMarker(row);
    }

    // --- visuals ---------------------------------------------------------------

    private void ApplyTabVisuals()
    {
        if (m_tabNormalLabel != null)
        {
            m_tabNormalLabel.color = IsCustom ? Dim(T.BorderWhite) : T.AccentLime;
        }
        if (m_tabCustomLabel != null)
        {
            m_tabCustomLabel.color = IsCustom ? T.AccentLime : Dim(T.BorderWhite);
        }
        if (m_sliderGroup != null)
        {
            // NORMAL: gauges visible but locked at neutral and dimmed.
            m_sliderGroup.alpha = IsCustom ? 1f : 0.45f;
            m_sliderGroup.interactable = IsCustom;
            m_sliderGroup.blocksRaycasts = false;
        }
        for (int i = 0; i < m_rows.Count; i++)
        {
            SliderRow row = m_rows[i];
            UpdateMarker(row);
            if (row.Label != null)
            {
                bool focused = IsCustom && i == m_focusedSlider;
                row.Label.color = focused ? T.AccentLime : T.BorderWhite;
            }
        }
    }

    private void UpdateMarker(SliderRow row)
    {
        if (row.Marker == null)
        {
            return;
        }
        float x = Mathf.Lerp(MarkerMinX, MarkerMaxX, row.Get(m_preset));
        row.Marker.anchoredPosition = new Vector2(x, row.Marker.anchoredPosition.y);
    }

    // --- uGUI helpers (plain uGUI; bold built-in font, design.md §10) ---------

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Color Dim(Color c)
    {
        return Color.Lerp(c, Color.black, 0.3f);
    }

    private static Font MenuFont()
    {
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private static Text CreateText(RectTransform parent, string name, string content,
        float size, Color color, Vector2 anchor, TextAnchor align)
    {
        return CreateTextIn(parent, name, content, Mathf.RoundToInt(size), color,
            anchor, Vector2.zero, align);
    }

    private static Text CreateTextIn(RectTransform parent, string name, string content,
        int size, Color color, Vector2 anchor, Vector2 anchoredPosition, TextAnchor align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = anchor;
        rect.sizeDelta = new Vector2(0f, size * 1.6f);
        rect.anchoredPosition = anchoredPosition;

        Text text = go.AddComponent<Text>();
        text.font = MenuFont();
        text.fontStyle = FontStyle.Bold;
        text.fontSize = size;
        text.color = color;
        text.alignment = align;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = content;
        text.raycastTarget = false;

        Outline outline = go.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(size * 0.03f, -size * 0.03f);
        return text;
    }

    private static Text EnsureText(Transform tf, string content, int size, Color color)
    {
        if (tf == null)
        {
            return null;
        }
        Text text = tf.GetComponent<Text>();
        if (text != null)
        {
            text.text = content;
            text.fontSize = size;
            text.color = color;
        }
        return text;
    }

    /// <summary>Overwrites a prefab child's text (title bar / hints); a
    /// missing child is ignored (the prefab ships with placeholder text).</summary>
    private static void SetText(Transform tf, string content, int size, Color color)
    {
        EnsureText(tf, content, size, color);
    }
}

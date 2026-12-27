using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WaveRace86; // RiderDefinition, MenuTheme

// Wave Race 86 — styled Circuit Ranking screen (OpenSpec task 6.7).
//
// Binding from openspec/changes/build-wave-race-86/specs/menu-visual-design/
// spec.md "Circuit Ranking layout": a teal/cyan plate with a CIRCUIT RANKING
// header, 4 rows of rank number + watercraft thumbnail + rider name + POINTS
// value, and a bottom POINTS NEEDED TO ADVANCE line; the first-place rank is
// highlighted green (menu-style.md Screen 3: the lime accent carries the
// 1st-place rank and the points values; assumptions-log 6.7 fix 5). Row
// separators are subtle dark-teal lines (Separator_Line sprite).
//
// Data comes from a real ChampionshipCircuit: MenuController (RacePause role)
// creates the scene-local circuit after a Championship race ends, submits
// RaceManager.FinishOrder and hands the circuit here — standings, points and
// the advancement threshold are then real rules data (ChampionshipCircuit,
// Scoring). Multi-round circuit progression across scene loads is out of 6.7
// scope (assumptions-log 6.7 fix 4).
//
// Look only — built in code from the wired RankingRow prefab / Plate_Ranking
// sprite with code fallbacks, like WatercraftSelectScreen.

/// <summary>
/// The Circuit Ranking screen: teal plate, header, four standings rows and
/// the points-needed-to-advance line. Plain uGUI, headless-safe.
/// </summary>
public class CircuitRankingScreen
{
    // --- wired references (SceneBuilder assigns; null → code fallback) ------

    public MenuTheme Theme;
    public GameObject RankingRowPrefab;
    public Sprite PlateRankingSprite;
    public Sprite BackdropSprite;
    public Sprite SeparatorSprite;

    private RectTransform m_root;
    private RectTransform m_parent;
    private readonly ChampionshipCircuit m_circuit;
    private readonly List<GameObject> m_rows = new List<GameObject>();
    private MenuTheme m_theme;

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

    /// <param name="parent">Overlay root to build under (the race canvas).</param>
    /// <param name="circuit">The finished circuit: standings, points and the
    /// advancement threshold are read from it.</param>
    public CircuitRankingScreen(RectTransform parent, ChampionshipCircuit circuit)
    {
        m_parent = parent;
        m_circuit = circuit;
    }

    /// <summary>
    /// Builds the uGUI tree. Call after assigning the wired references
    /// (SceneBuilder/MenuController assign them between construction and
    /// build; headless tests build without assets via the code fallbacks).
    /// </summary>
    public void Build()
    {
        m_root = new GameObject("CircuitRankingScreen").AddComponent<RectTransform>();
        m_root.SetParent(m_parent, false);
        Stretch(m_root);

        BuildDimmer();
        RectTransform plate = BuildPlate(m_circuit);
        BuildRows(plate, m_circuit);
        BuildAdvanceLine(m_circuit);
    }

    // --- construction ---------------------------------------------------------

    private void BuildDimmer()
    {
        // The ranking covers the frozen race view (the pause dim pattern).
        GameObject go = new GameObject("Dimmer", typeof(RectTransform));
        go.transform.SetParent(m_root, false);
        Stretch(go.GetComponent<RectTransform>());
        Image img = go.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.55f);
        img.raycastTarget = false;
    }

    private RectTransform BuildPlate(ChampionshipCircuit circuit)
    {
        GameObject plate = new GameObject("RankingPlate", typeof(RectTransform));
        plate.transform.SetParent(m_root, false);
        RectTransform rt = plate.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(720f, 560f);
        Image img = plate.AddComponent<Image>();
        img.sprite = PlateRankingSprite;
        img.type = PlateRankingSprite != null
            ? Image.Type.Sliced : Image.Type.Simple;
        img.color = PlateRankingSprite != null
            ? Color.white : T.RankingTealTop;
        img.raycastTarget = false;

        CreateTextIn(rt, "Header", "CIRCUIT RANKING", 40, T.BorderWhite,
            new Vector2(0.5f, 1f), new Vector2(0f, -44f), TextAnchor.MiddleCenter);
        return rt;
    }

    private void BuildRows(RectTransform plate, ChampionshipCircuit circuit)
    {
        // Four standings rows (spec "Circuit Ranking layout"): rank number
        // (1st in the lime accent), thumbnail, rider name and "POINTS n";
        // subtle dark-teal separators between rows.
        IReadOnlyList<int> standings = circuit != null ? circuit.Standings() : null;
        float rowHeight = 84f;
        float startY = -120f;

        for (int i = 0; i < ChampionshipCircuit.RacerCount; i++)
        {
            int racerId = standings != null && i < standings.Count
                ? standings[i]
                : (i + 1); // headless fallback: ids 1..4
            RiderDefinition rider = RiderDefinition.GetDefaultRider(racerId);
            int points = circuit != null ? circuit.Points(racerId) : 0;

            GameObject row;
            if (RankingRowPrefab != null)
            {
                row = Object.Instantiate(RankingRowPrefab, plate);
            }
            else
            {
                row = new GameObject("RankingRow" + i, typeof(RectTransform));
                row.transform.SetParent(plate, false);
                // Fallback thumbnail: the small dark square the prefab's
                // "Thumb" child occupies (spec: rank + thumbnail + name + points).
                GameObject thumb = new GameObject("Thumb", typeof(RectTransform));
                thumb.transform.SetParent(row.transform, false);
                RectTransform thumbRt = thumb.GetComponent<RectTransform>();
                thumbRt.anchorMin = thumbRt.anchorMax = new Vector2(0f, 0.5f);
                thumbRt.sizeDelta = new Vector2(48f, 48f);
                thumbRt.anchoredPosition = new Vector2(72f, 0f);
                Image thumbImg = thumb.AddComponent<Image>();
                thumbImg.color = new Color(16f / 255f, 16f / 255f, 19f / 255f, 1f);
                thumbImg.raycastTarget = false;
            }

            RectTransform rowRt = row.GetComponent<RectTransform>();
            rowRt.anchorMin = rowRt.anchorMax = new Vector2(0.5f, 1f);
            rowRt.sizeDelta = new Vector2(640f, rowHeight);
            rowRt.anchoredPosition = new Vector2(0f, startY - i * rowHeight);
            row.name = "Row" + i;

            // 1st place highlighted green (menu-style Screen 3; the palette's
            // lime accent carries it — assumptions-log 6.7 fix 5).
            Color rankColor = i == 0 ? T.AccentLime : T.BorderWhite;
            SetChildText(row.transform, "Rank", (i + 1).ToString(), 32, rankColor);
            SetChildText(row.transform, "Name",
                rider != null ? rider.DisplayName.ToUpperInvariant() : "RIDER",
                26, T.BorderWhite);
            SetChildText(row.transform, "Points", "POINTS " + points, 16, T.AccentLime);

            m_rows.Add(row);

            // Separator below every row except the last.
            if (i < ChampionshipCircuit.RacerCount - 1)
            {
                GameObject sep = new GameObject("Separator" + i, typeof(RectTransform));
                sep.transform.SetParent(plate, false);
                RectTransform sepRt = sep.GetComponent<RectTransform>();
                sepRt.anchorMin = sepRt.anchorMax = new Vector2(0.5f, 1f);
                sepRt.sizeDelta = new Vector2(600f, 2f);
                sepRt.anchoredPosition = new Vector2(0f, startY - (i + 1) * rowHeight);
                Image sepImg = sep.AddComponent<Image>();
                sepImg.sprite = SeparatorSprite;
                sepImg.type = SeparatorSprite != null
                    ? Image.Type.Sliced : Image.Type.Simple;
                sepImg.color = SeparatorSprite != null
                    ? Color.white
                    : Color.Lerp(T.PlateDark, Color.black, 0.35f);
                sepImg.raycastTarget = false;
            }
        }
    }

    private void BuildAdvanceLine(ChampionshipCircuit circuit)
    {
        // Bottom line: "POINTS NEEDED TO ADVANCE n" — the exact threshold for
        // the next round (spec scenario "Show rankings"); the circuit's own
        // rules data decides it (Scoring.PointsRequired).
        RaceDifficulty difficulty = circuit != null
            ? circuit.Difficulty
            : RaceDifficulty.Normal;
        int roundsDone = circuit != null ? circuit.RoundsCompleted : 0;
        // The threshold for the round just about to be raced; a cleared
        // circuit keeps showing the final round's threshold (PointsRequired
        // returns 0 past the table, so clamp instead).
        int nextRound = Mathf.Min(roundsDone + 1,
            Scoring.AdvancementTable(difficulty).Length);
        string text = "POINTS NEEDED TO ADVANCE  "
            + Scoring.PointsRequired(difficulty, nextRound);

        CreateTextIn(m_root, "AdvanceLine", text, 24, T.AccentLime,
            new Vector2(0.5f, 0f), new Vector2(0f, 36f), TextAnchor.MiddleCenter);
    }

    // --- uGUI helpers ----------------------------------------------------------

    private static void SetChildText(Transform parent, string childName, string content,
        int size, Color color)
    {
        Transform tf = parent.Find(childName);
        if (tf == null)
        {
            return;
        }
        Text text = tf.GetComponent<Text>();
        if (text != null)
        {
            text.text = content;
            text.fontSize = size;
            text.color = color;
        }
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Font MenuFont()
    {
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
}
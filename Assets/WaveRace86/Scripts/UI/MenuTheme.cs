using UnityEngine;

// Wave Race 86 — shared menu palette (OpenSpec task 6.6).
//
// Single source of truth for the menu colors of design/menu-style.md
// "Palette (for MenuTheme.asset)" and the "Shared menu theme" requirement of
// openspec/changes/build-wave-race-86/specs/menu-visual-design/spec.md: every
// menu screen shares glossy dark-teal/green gradient plates, thin white/green
// borders, bold condensed uppercase white labels, the lime accent for
// selection and values, the mottled purple submenu backdrop and the cyan
// preview panels.
//
// Editor/MenuSpriteFactory.cs bakes these colors into the procedural 9-slice
// sprites (Assets/WaveRace86/Art/UI/Sprites/) and the MenuTheme.asset instance
// (Assets/WaveRace86/Art/UI/); the task 6.7 screens tint their labels with the
// same tokens. No UI artwork is imported (design.md Decision 10).

/// <summary>
/// Palette ScriptableObject shared by all menu screens. One generated instance
/// lives at <c>Assets/WaveRace86/Art/UI/MenuTheme.asset</c>
/// (created by <c>MenuSpriteFactory.Build</c>); screens reference it instead of
/// hard-coding colors so the whole menu restyles from one asset.
/// </summary>
[CreateAssetMenu(fileName = "MenuTheme", menuName = "Wave Race 86/Menu Theme", order = 86)]
public class MenuTheme : ScriptableObject
{
    // --- Plates (menu-style.md "Palette") ---

    [Tooltip("Plate gradient bottom / border shadow (#0E3B4A).")]
    public Color PlateDark = Hex("#0E3B4A");

    [Tooltip("Main menu / title bar gradient top (#1E7A4B).")]
    public Color PlateGreenTop = Hex("#1E7A4B");

    [Tooltip("Main menu / title bar gradient bottom (#0E3B2E).")]
    public Color PlateGreenBottom = Hex("#0E3B2E");

    [Tooltip("Selection, points values and slider markers (#B6E52A).")]
    public Color AccentLime = Hex("#B6E52A");

    [Tooltip("Thin borders and labels (#E8FFFF).")]
    public Color BorderWhite = Hex("#E8FFFF");

    [Tooltip("Circuit ranking plate gradient top (#0B6E7A).")]
    public Color RankingTealTop = Hex("#0B6E7A");

    [Tooltip("Circuit ranking plate gradient bottom (#0E4B5A).")]
    public Color RankingTealBottom = Hex("#0E4B5A");

    [Tooltip("Mottled submenu backdrop (#6A4B7A).")]
    public Color BackdropPurple = Hex("#6A4B7A");

    [Tooltip("Rider preview gradient top (#29A9E0).")]
    public Color PreviewCyanTop = Hex("#29A9E0");

    [Tooltip("Rider preview gradient bottom (#7FD8F0).")]
    public Color PreviewCyanBottom = Hex("#7FD8F0");

    // --- Tuning sliders (menu-style.md Screen 2) ---

    [Tooltip("Slider gradient start — LIGHT / LOOSE / DASH side (#D23B3B).")]
    public Color SliderRed = Hex("#D23B3B");

    [Tooltip("Slider gradient middle (#E8C22A).")]
    public Color SliderYellow = Hex("#E8C22A");

    [Tooltip("Slider gradient end — HEAVY / TIGHT / TOP END side (#3B4FD2).")]
    public Color SliderBlue = Hex("#3B4FD2");

    /// <summary>
    /// Parses "#RRGGBB" (or "#AARRGGBB") into a <see cref="Color"/> with the
    /// hex bytes taken as gamma values, matching the menu-style.md palette
    /// table; bad input falls back to magenta so a typo is visible, not silent.
    /// </summary>
    public static Color Hex(string html)
    {
        return ColorUtility.TryParseHtmlString(html, out Color c) ? c : Color.magenta;
    }
}
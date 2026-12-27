// Wave Race 86 — 2P VS split-screen mode (OpenSpec task 6.4).
//
// Binding from openspec/changes/build-wave-race-86/specs/game-modes/spec.md
// "2P VS split screen": "Two-player versus SHALL split the screen vertically
// (player one on top), allow independent watercraft selection with alternate
// colors, and offer an optional handicap giving player two a slightly higher
// top speed." Scenario "Handicap race": with the handicap on, player two's
// top-speed band is multiplied by 1.05 while the MAX endpoint stays capped at
// Constants.MaxSpeed (design/assumptions-log.md task 6.4). The race ends when
// either player reaches the goal or retires.
//
// Pure C# rules (design.md Decision 3 pattern, like Scoring/ChampionshipCircuit):
// the Race scene driver feeds player finishes/retires; all end-condition and
// handicap logic lives here and is exercised headlessly by WaveRace86SelfTest.
// The scene side (second watercraft, second camera) is wired by
// <see cref="TwoPlayerRaceSetup"/>, which MenuController adds for
// RaceSelection.Mode == TwoPlayerVs.

using UnityEngine;
using WaveRace86; // RiderDefinition, CourseLibrary (via CourseDefinition namespace check)

/// <summary>
/// One 2P VS run: split-screen layout, the optional top-speed handicap and the
/// "first to goal / either retires" end condition. Deterministic and
/// headless-testable; no Unity state beyond the optional scene wiring below.
/// </summary>
public sealed class TwoPlayerVs
{
    /// <summary>
    /// Handicap top-speed multiplier for player two (spec "slightly higher top
    /// speed"; research-log 6.4 — WR64 gave the trailing player a boost). The
    /// JetskiController applies it over the whole cruise→top-speed band and
    /// hard-caps the MAX endpoint at <see cref="Constants.MaxSpeed"/>.
    /// </summary>
    public const float HandicapTopSpeedMultiplier = 1.05f;

    /// <summary>Player one (top half of the split screen).</summary>
    public const int PlayerOne = 1;

    /// <summary>Player two (bottom half; receives the handicap).</summary>
    public const int PlayerTwo = 2;

    private readonly bool m_handicap;
    private int m_finishedPlayer; // 0 while nobody finished
    private int m_retiredPlayer;  // 0 while nobody retired

    /// <param name="handicap">Optional handicap: player two's top-speed band is
    /// multiplied by <see cref="HandicapTopSpeedMultiplier"/>.</param>
    public TwoPlayerVs(bool handicap)
    {
        m_handicap = handicap;
    }

    /// <summary>True when the handicap is active for this run.</summary>
    public bool HandicapEnabled => m_handicap;

    /// <summary>The top-speed factor player two's jetski carries: the handicap
    /// multiplier when enabled, 1 otherwise (every non-handicap run keeps the
    /// pre-6.4 behaviour).</summary>
    public float HandicapFactor(int player)
    {
        return m_handicap && player == PlayerTwo ? HandicapTopSpeedMultiplier : 1f;
    }

    /// <summary>
    /// The alternate body color for a player (spec "alternate colors"): player
    /// one keeps the rider's default color, player two gets the shifted hue so
    /// the two watercraft stay distinguishable on the split screen. Deterministic
    /// RGB values, no random state.
    /// </summary>
    public static Color AlternateColor(int player)
    {
        // Base palette from design/menu-style.md; P2 shifts toward orange.
        return player == PlayerTwo
            ? new Color(1.00f, 0.45f, 0.10f) // P2: sunset orange
            : new Color(0.10f, 0.55f, 1.00f); // P1: wave blue
    }

    /// <summary>True when the run is over: a player finished (reached the goal)
    /// or retired (missed out / gave up) — spec "ends when either player reaches
    /// the goal or retires".</summary>
    public bool IsOver => m_finishedPlayer != 0 || m_retiredPlayer != 0;

    /// <summary>The winner's player id, or 0 when the run is not over or ended
    /// by a retirement without a finish (no winner).</summary>
    public int WinnerPlayer
    {
        get
        {
            if (m_finishedPlayer != 0)
            {
                return m_finishedPlayer;
            }
            // Both retired with no finish: no winner. A retirement after the
            // other player already finished never gets here (IsOver stops it).
            return 0;
        }
    }

    /// <summary>
    /// Reports that a player crossed the goal. First finish wins and ends the
    /// run; later calls are ignored (the run is over). Returns false when the
    /// run is already over or the player id is not 1/2.
    /// </summary>
    public bool SubmitFinish(int player)
    {
        if (IsOver || (player != PlayerOne && player != PlayerTwo))
        {
            return false;
        }
        m_finishedPlayer = player;
        return true;
    }

    /// <summary>
    /// Reports that a player retired (5th course out / quit). Ends the run; if
    /// the other player already finished the winner stands, otherwise the run
    /// ends without a winner. Returns false when the run is already over or the
    /// player id is not 1/2.
    /// </summary>
    public bool SubmitRetire(int player)
    {
        if (IsOver || (player != PlayerOne && player != PlayerTwo))
        {
            return false;
        }
        m_retiredPlayer = player;
        return true;
    }

    /// <summary>
    /// The split-screen camera viewports (spec "split the screen vertically,
    /// player one on top"): P1 owns the top half, P2 the bottom half. Returned
    /// as normalized screen rects for <see cref="Camera.rect"/>.
    /// </summary>
    public static Rect SplitScreenRect(int player)
    {
        return player == PlayerTwo
            ? new Rect(0f, 0f, 1f, 0.5f)  // bottom half
            : new Rect(0f, 0.5f, 1f, 0.5f); // top half
    }
}

/// <summary>
/// Scene-side 2P VS wiring (task 6.4): MenuController adds this component in
/// the Race scene when <see cref="RaceSelection.Mode"/> is TwoPlayerVs. It
/// finds up to two <see cref="JetskiController"/>s, assigns the alternate
/// colors, applies the handicap factor to player two and splits the cameras
/// vertically (P1 top). Defensive: with a single watercraft in the scene it
/// logs a warning and leaves the scene untouched — the pure
/// <see cref="TwoPlayerVs"/> rules still run headlessly.
/// </summary>
public class TwoPlayerRaceSetup : MonoBehaviour
{
    [Tooltip("Optional handicap toggle; SceneBuilder/MenuController sets it from " +
             "the mode setup (default on per the spec's handicap scenario).")]
    public bool Handicap = true;

    private TwoPlayerVs m_run;

    private void Start()
    {
        m_run = new TwoPlayerVs(Handicap);

        // Task 6.9: the 2P VS course runs the orientation the player picked in
        // Options → COURSE ORIENTATION (GameOptions.CourseOrientation); the
        // course instantiation applies it via CourseLibrary.Get(id, variant)
        // when it lands (records key by (courseId, variant) as usual).

        JetskiController[] jetskis = FindObjectsByType<JetskiController>(
            FindObjectsSortMode.None);
        if (jetskis.Length == 0)
        {
            Debug.LogWarning("TwoPlayerRaceSetup: no JetskiController in the scene.");
            return;
        }
        if (jetskis.Length < 2)
        {
            Debug.LogWarning(
                "TwoPlayerRaceSetup: only one watercraft in the Race scene; " +
                "split screen needs two (second watercraft arrives with course " +
                "instantiation).");
        }

        // Player one: default color, no handicap. Player two: alternate color
        // + handicap top-speed factor (spec "alternate colors", "handicap").
        ApplyTo(jetskis[0], TwoPlayerVs.PlayerOne);
        if (jetskis.Length > 1)
        {
            ApplyTo(jetskis[1], TwoPlayerVs.PlayerTwo);
            SplitCameras();
        }
    }

    private void ApplyTo(JetskiController jetski, int player)
    {
        if (jetski == null)
        {
            return;
        }
        jetski.HandicapTopSpeedFactor = m_run.HandicapFactor(player);

        Renderer body = jetski.GetComponentInChildren<Renderer>();
        if (body != null)
        {
            body.material.color = TwoPlayerVs.AlternateColor(player);
        }
    }

    private void SplitCameras()
    {
        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsSortMode.None);
        System.Array.Sort(cameras, (a, b) => a.depth.CompareTo(b.depth));
        if (cameras.Length == 0)
        {
            return;
        }
        // First (lowest depth) camera shows P1 on top; a second camera (or the
        // same one split via two viewports — single-camera split needs a second
        // camera, so we only split when there are two) shows P2 below.
        cameras[0].rect = TwoPlayerVs.SplitScreenRect(TwoPlayerVs.PlayerOne);
        if (cameras.Length > 1)
        {
            cameras[1].rect = TwoPlayerVs.SplitScreenRect(TwoPlayerVs.PlayerTwo);
        }
    }

    /// <summary>The rules instance for tests/driver code (null before Start).</summary>
    public TwoPlayerVs Run => m_run;
}
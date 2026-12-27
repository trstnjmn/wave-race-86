// Wave Race 86 — acrobatic move detection for Stunt Mode.
//
// design.md Decision 3 pattern: TrickDetector is the thin driver-side piece —
// it classifies a Control Stick gesture into one of the six spec moves and
// forwards start/land/fail events to the pure StuntRun (task 6.5). It never
// reads Input directly (design.md Decision 2 platform boundary: nothing under
// Stunt/ touches Input); the race driver samples IInputSource.Trick/Steer and
// feeds ReportStickSamples, or WaveRace86SelfTest feeds synthetic gestures.
//
// Move set is binding from specs/stunt-system/spec.md: Flip (vertical spin),
// Barrel Roll (horizontal spin), Handstand, Backwards, Standing and
// Somersault. Gesture shapes follow the WR64 manual/FAQ trick inputs
// (design/research-log.md entry 6.5): Flip = stick up then down while
// airborne, Barrel Roll = horizontal sweep while airborne, Handstand =
// throttle released + stick down then up on the water, Backwards = clockwise
// stick rotation held down, Standing = counter-clockwise rotation held up,
// Somersault = double vertical rotation (up-down-up-down) while airborne.

using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>The six acrobatic moves the stunt-system spec requires, plus
/// <see cref="None"/> for "no move detected".</summary>
public enum TrickMoveType
{
    /// <summary>No acrobatic move.</summary>
    None,

    /// <summary>Vertical spin off a ramp (backflip family).</summary>
    Flip,

    /// <summary>Horizontal spin off a ramp (twist family).</summary>
    BarrelRoll,

    /// <summary>Rider stands on the handlebars while riding.</summary>
    Handstand,

    /// <summary>Riding backwards.</summary>
    Backwards,

    /// <summary>Riding standing up.</summary>
    Standing,

    /// <summary>Double rotation / somersault (highest base points).</summary>
    Somersault,
}

/// <summary>
/// Thin adapter: classifies stick gestures into <see cref="TrickMoveType"/>
/// and forwards ramp-gated move start, landing and failed-jump events to the
/// bound <see cref="StuntRun"/>. All scoring rules live in StuntRun.
/// </summary>
public class TrickDetector : MonoBehaviour
{
    /// <summary>Raised when a ramp-gated move actually starts (gate passed).</summary>
    public event Action<TrickMoveType> MoveStarted;

    /// <summary>Raised after a landed move: move type and points awarded
    /// (accuracy + repeat penalty already applied by StuntRun).</summary>
    public event Action<TrickMoveType, int> MoveScored;

    private StuntRun m_run;

    /// <summary>Bind the stunt run that receives the move events (call before
    /// the first gesture).</summary>
    public void Bind(StuntRun run)
    {
        m_run = run;
    }

    /// <summary>
    /// Classify a recorded stick gesture (design.md Decision 3: pure, so the
    /// self-test can feed synthetic sample lists headlessly). Stick plane:
    /// +x right, +y up; positive accumulated rotation = counter-clockwise.
    /// </summary>
    public static TrickMoveType ClassifyGesture(
        IReadOnlyList<Vector2> stickSamples, bool airborne, bool throttleReleased)
    {
        if (stickSamples == null || stickSamples.Count < 2)
        {
            return TrickMoveType.None;
        }

        // Accumulated signed rotation between successive samples.
        float rotation = 0f;
        for (int i = 1; i < stickSamples.Count; i++)
        {
            rotation += SignedAngleDegrees(stickSamples[i - 1], stickSamples[i]);
        }

        Vector2 last = stickSamples[stickSamples.Count - 1];
        bool upSeen = false, downSeen = false, leftSeen = false, rightSeen = false;
        int verticalReversals = 0;
        int lastVerticalSign = 0;
        for (int i = 0; i < stickSamples.Count; i++)
        {
            Vector2 s = stickSamples[i];
            if (s.y >= 0.5f) upSeen = true;
            if (s.y <= -0.5f) downSeen = true;
            if (s.x <= -0.5f) leftSeen = true;
            if (s.x >= 0.5f) rightSeen = true;

            // Dominant vertical direction changes (hysteresis at |y| >= 0.25):
            // up→down counts once, up→down→up→down counts three times.
            if (Mathf.Abs(s.y) >= 0.25f)
            {
                int sign = s.y > 0f ? 1 : -1;
                if (lastVerticalSign != 0 && sign != lastVerticalSign)
                {
                    verticalReversals++;
                }
                lastVerticalSign = sign;
            }
        }

        if (!airborne)
        {
            // Handstand: throttle released, stick down then up and hold.
            if (throttleReleased && downSeen && last.y >= 0.5f && verticalReversals <= 1)
            {
                return TrickMoveType.Handstand;
            }
            // Rotation moves need a real sweep: at least one sideways sample,
            // so a pure vertical stick flip (degenerate 180° turn) is no move.
            bool hasHorizontalSweep = false;
            for (int i = 0; i < stickSamples.Count && !hasHorizontalSweep; i++)
            {
                if (Mathf.Abs(stickSamples[i].x) >= 0.5f)
                {
                    hasHorizontalSweep = true;
                }
            }
            if (hasHorizontalSweep)
            {
                // Backwards: clockwise rotation (negative), held down.
                if (rotation <= -90f && last.y <= -0.5f)
                {
                    return TrickMoveType.Backwards;
                }
                // Standing: counter-clockwise rotation (positive), held up.
                if (rotation >= 90f && last.y >= 0.5f)
                {
                    return TrickMoveType.Standing;
                }
            }
            return TrickMoveType.None;
        }

        // Airborne: horizontal sweep with no vertical component = Barrel Roll.
        if (leftSeen && rightSeen && verticalReversals == 0)
        {
            return TrickMoveType.BarrelRoll;
        }
        if (upSeen && downSeen)
        {
            // Single vertical rotation (up then down) = Flip;
            // double rotation (up-down-up-down) = Somersault.
            if (verticalReversals == 1)
            {
                return TrickMoveType.Flip;
            }
            if (verticalReversals >= 3)
            {
                return TrickMoveType.Somersault;
            }
        }
        return TrickMoveType.None;
    }

    /// <summary>
    /// Feed one recorded stick sample (headless entry point; the race driver
    /// calls this per frame while the Trick action is held). Classification
    /// itself happens in <see cref="ClassifyGesture"/> on the full sample list.
    /// </summary>
    public void ReportStickSample(Vector2 stick)
    {
        m_samples.Add(stick);
        if (m_samples.Count > MaxGestureSamples)
        {
            m_samples.RemoveAt(0);
        }
    }

    /// <summary>Clear the gesture sample buffer between tricks.</summary>
    public void ResetGesture()
    {
        m_samples.Clear();
    }

    /// <summary>Classify the samples recorded since the last
    /// <see cref="ResetGesture"/> (instance convenience over the pure
    /// <see cref="ClassifyGesture"/>).</summary>
    public TrickMoveType ClassifyCurrentGesture(bool airborne, bool throttleReleased)
    {
        return ClassifyGesture(m_samples, airborne, throttleReleased);
    }

    /// <summary>
    /// Start a move through the ramp speed gate: forwards to
    /// <see cref="StuntRun.TryStartMove"/> and raises <see cref="MoveStarted"/>
    /// only when the gate passed. Returns false below
    /// <see cref="StuntRun.RampMinimumSpeed"/> (no move, no points).
    /// </summary>
    public bool ReportMoveStart(TrickMoveType move, float speed)
    {
        bool started = m_run != null && m_run.TryStartMove(move, speed);
        if (started)
        {
            MoveStarted?.Invoke(move);
        }
        return started;
    }

    /// <summary>
    /// Land the active move: forwards the landing accuracy to
    /// <see cref="StuntRun.CompleteMove"/> and raises <see cref="MoveScored"/>
    /// with the awarded points (0 when nothing was active).
    /// </summary>
    public void ReportMoveLanded(bool cleanLanding)
    {
        if (m_run == null)
        {
            return;
        }
        TrickMoveType move = m_run.ActiveMove;
        int points = m_run.CompleteMove(cleanLanding);
        if (move != TrickMoveType.None)
        {
            MoveScored?.Invoke(move, points);
        }
    }

    /// <summary>Report a jump that never lands: no points (StuntRun drops it).</summary>
    public void ReportFailedJump()
    {
        m_run?.ReportFailedJump();
    }

    /// <summary>Largest gesture buffer kept for <see cref="ClassifyGesture"/>.</summary>
    public const int MaxGestureSamples = 32;

    private readonly List<Vector2> m_samples = new List<Vector2>(MaxGestureSamples);

    /// <summary>Signed angle (degrees) from <paramref name="from"/> to
    /// <paramref name="to"/> in the stick plane: positive = counter-clockwise.</summary>
    private static float SignedAngleDegrees(Vector2 from, Vector2 to)
    {
        float cross = from.x * to.y - from.y * to.x;
        float dot = Vector2.Dot(from, to);
        return Mathf.Atan2(cross, dot) * Mathf.Rad2Deg;
    }
}
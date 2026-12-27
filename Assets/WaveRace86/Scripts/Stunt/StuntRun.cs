// Wave Race 86 — pure stunt-mode scoring state.
//
// design.md Decision 3 pattern (pure C# state + thin MonoBehaviour driver):
// StuntRun holds every Stunt Mode rule as a pure method; CheckpointGate,
// RingGate and TrickDetector (same folder, task 6.5) only forward trigger
// events, and WaveRace86SelfTest.Run exercises the class headlessly in batch
// mode. Rules are binding from
// openspec/changes/build-wave-race-86/specs/stunt-system/spec.md and the Wave
// Race 64 manual (design/research-log.md entry 6.5):
//   - 4 checkpoints split the course into sections; a checkpoint missed before
//     its time limit expires ends the run with the current total score.
//   - Time Score: 5 points per 0.1 s remaining at a checkpoint (6.5 s → 325).
//   - Ring Score: 50 points per ring, each consecutive ring adds +50 more, a
//     missed ring resets the chain to the 50-point base.
//   - Stunt Score: per move type and landing accuracy (sloppy = 50%).
//   - Repeat penalty: the 3rd and later attempts of the same move score less.
//   - Ramp speed gate: acrobatic moves need enough speed before a ramp; a
//     failed jump awards no stunt points.
// Base point values and the ramp/checkpoint constants are documented in
// design/assumptions-log.md (entry 6.5).

using System.Collections.Generic;
using UnityEngine;

/// <summary>How a stunt run ended.</summary>
public enum StuntRunEnd
{
    /// <summary>Run still going: checkpoints remaining, time on the clock.</summary>
    None,

    /// <summary>Time ran out before the next checkpoint: run over, keep the score.</summary>
    TimeUp,

    /// <summary>All sections cleared: run complete with the accumulated score.</summary>
    Completed,
}

/// <summary>
/// Pure, headless-testable Stunt Mode scoring: checkpoint time score, the
/// consecutive-ring chain, acrobatic stunt scores with landing accuracy and
/// the repeat penalty, plus the ramp speed gate. No Unity API beyond
/// <see cref="Mathf"/>; the gate adapters (task 6.5) drive it from trigger
/// events.
/// </summary>
public sealed class StuntRun
{
    // --- Binding constants (specs/stunt-system/spec.md; assumptions-log 6.5) ---

    /// <summary>Sections per stunt course: the run is split into 4 checkpoints.</summary>
    public const int CheckpointCount = 4;

    /// <summary>Time Score: points per 0.1 s remaining at a checkpoint.</summary>
    public const float PointsPerTenthOfSecond = 5f;

    /// <summary>Ring Score: base points for one ring.</summary>
    public const int RingBasePoints = 50;

    /// <summary>Ring Score: extra points each consecutive ring adds on top.</summary>
    public const int RingStepPoints = 50;

    /// <summary>Minimum watercraft speed (m/s) before a ramp for an acrobatic
    /// move to start; below it no move starts and no Stunt Score is awarded
    /// (assumptions-log 6.5).</summary>
    public const float RampMinimumSpeed = 12f;

    /// <summary>Accuracy factor for a sloppy landing (legs out of position):
    /// 50% of the move's points (spec scenario "Sloppy landing").</summary>
    public const float SloppyLandingAccuracy = 0.5f;

    /// <summary>Attempts of one move that still score in full before the
    /// repeat penalty kicks in; the 3rd and later attempts score
    /// <see cref="RepeatPenaltyFactor"/> of the normal points.</summary>
    public const int FullScoreAttempts = 2;

    /// <summary>Score factor for repeated moves (3rd attempt onwards).</summary>
    public const float RepeatPenaltyFactor = 0.5f;

    private readonly float m_checkpointLimit;
    private readonly int m_checkpointCount;
    private readonly Dictionary<TrickMoveType, int> m_moveAttempts =
        new Dictionary<TrickMoveType, int>();

    private float m_timeRemaining;
    private int m_checkpointsPassed;
    private int m_ringStreak;
    private int m_timeScore;
    private int m_ringScore;
    private int m_stuntScore;
    private TrickMoveType m_activeMove = TrickMoveType.None;
    private bool m_moveActive;

    /// <param name="checkpointTimeLimit">Seconds allowed per checkpoint section
    /// before the run ends; defaults to 30 s (assumptions-log 6.5).</param>
    /// <param name="checkpointCount">Sections per course; default
    /// <see cref="CheckpointCount"/> (4) per the stunt-system spec.</param>
    public StuntRun(float checkpointTimeLimit = 30f, int checkpointCount = CheckpointCount)
    {
        m_checkpointLimit = checkpointTimeLimit > 0f ? checkpointTimeLimit : 30f;
        m_checkpointCount = checkpointCount > 0 ? checkpointCount : CheckpointCount;
        m_timeRemaining = m_checkpointLimit;
    }

    /// <summary>Seconds left before the current checkpoint deadline.</summary>
    public float TimeRemaining => m_timeRemaining;

    /// <summary>Checkpoints passed so far (0 … <see cref="CheckpointCount"/>).</summary>
    public int CheckpointsPassed => m_checkpointsPassed;

    /// <summary>Time Score: 5 points per 0.1 s remaining at passed checkpoints.</summary>
    public int TimeScore => m_timeScore;

    /// <summary>Ring Score: the consecutive-ring chain so far.</summary>
    public int RingScore => m_ringScore;

    /// <summary>Stunt Score: acrobatic moves with accuracy and repeat penalty.</summary>
    public int StuntScore => m_stuntScore;

    /// <summary>Total = Time + Ring + Stunt score; shown when the run ends.</summary>
    public int TotalScore => m_timeScore + m_ringScore + m_stuntScore;

    /// <summary>How the run ended, or <see cref="StuntRunEnd.None"/> while going.</summary>
    public StuntRunEnd End { get; private set; } = StuntRunEnd.None;

    /// <summary>True once the run ended (time up or all sections cleared).</summary>
    public bool IsRunOver => End != StuntRunEnd.None;

    /// <summary>The move currently in the air, or <see cref="TrickMoveType.None"/>
    /// when no ramp-gated move is active (TrickDetector reads it to raise events).</summary>
    public TrickMoveType ActiveMove => m_moveActive ? m_activeMove : TrickMoveType.None;

    /// <summary>Base Stunt points for one clean, unpenalised attempt of a move
    /// (WR64 FAQ values ÷ 10, research-log 6.5 / assumptions-log 6.5).</summary>
    public static int BaseStuntPoints(TrickMoveType move)
    {
        switch (move)
        {
            case TrickMoveType.Flip: return 110;
            case TrickMoveType.BarrelRoll: return 140;
            case TrickMoveType.Handstand: return 30;
            case TrickMoveType.Backwards: return 55;
            case TrickMoveType.Standing: return 15;
            case TrickMoveType.Somersault: return 220;
            default: return 0; // None: never scored
        }
    }

    /// <summary>
    /// Advance the checkpoint clock. When the deadline expires the run ends
    /// with the current total score (spec: "the run ends with the current total
    /// score shown"); nothing else changes afterwards.
    /// </summary>
    public void Tick(float deltaTime)
    {
        if (IsRunOver || deltaTime <= 0f)
        {
            return;
        }
        m_timeRemaining -= deltaTime;
        if (m_timeRemaining <= 0f)
        {
            m_timeRemaining = 0f;
            End = StuntRunEnd.TimeUp;
            m_moveActive = false; // a jump in progress scores nothing on time-up
        }
    }

    /// <summary>
    /// Pass the current checkpoint: award the Time Score for the time remaining
    /// (5 points per 0.1 s, floored to whole tenths), then reset the clock for
    /// the next section — or end the run as <see cref="StuntRunEnd.Completed"/>
    /// after the last section. Returns false when the run is already over or
    /// the checkpoint index is out of range.
    /// </summary>
    public bool PassCheckpoint()
    {
        if (IsRunOver || m_checkpointsPassed >= m_checkpointCount)
        {
            return false;
        }
        // 1e-3f epsilon absorbs float representation error (6.5 f * 10 f is
        // exact, but 30 f - 23.5 f style subtractions can land a hair low).
        int tenths = Mathf.FloorToInt(m_timeRemaining * 10f + 0.001f);
        m_timeScore += Mathf.RoundToInt(tenths * PointsPerTenthOfSecond);
        m_checkpointsPassed++;
        if (m_checkpointsPassed >= m_checkpointCount)
        {
            End = StuntRunEnd.Completed;
        }
        else
        {
            m_timeRemaining = m_checkpointLimit; // next section gets its own limit
        }
        return true;
    }

    /// <summary>
    /// Pass through a ring: 50 points for the first ring of a chain, +50 more
    /// for each consecutive ring (5 consecutive = 50+100+150+200+250 = 750).
    /// </summary>
    public void PassRing()
    {
        if (IsRunOver)
        {
            return;
        }
        m_ringStreak++;
        m_ringScore += RingBasePoints + (m_ringStreak - 1) * RingStepPoints;
    }

    /// <summary>
    /// Miss a ring: the consecutive bonus resets to the 50-point base (the
    /// points already earned stay; only the chain restarts).
    /// </summary>
    public void MissRing()
    {
        m_ringStreak = 0;
    }

    /// <summary>
    /// Ramp speed gate: an acrobatic move only starts when the craft carries at
    /// least <see cref="RampMinimumSpeed"/> before the ramp. Returns false (and
    /// starts nothing) below that speed, so no Stunt Score can be awarded for
    /// the attempt (spec: "Too slow for a ramp").
    /// </summary>
    public bool TryStartMove(TrickMoveType move, float speed)
    {
        if (IsRunOver || move == TrickMoveType.None || speed < RampMinimumSpeed)
        {
            return false;
        }
        m_activeMove = move;
        m_moveActive = true;
        return true;
    }

    /// <summary>
    /// A jump that never lands (crash/wipe-out) awards no stunt points: the
    /// move is dropped without scoring and counts as no attempt at all.
    /// </summary>
    public void ReportFailedJump()
    {
        m_moveActive = false;
        m_activeMove = TrickMoveType.None;
    }

    /// <summary>
    /// Land a started move: award BaseStuntPoints(move) × landing accuracy
    /// (clean 100%, sloppy 50%) × repeat penalty (3rd+ attempt of the same move
    /// 50%). Returns the points awarded (0 when no move was active, e.g. after
    /// a gated start or a failed jump).
    /// </summary>
    public int CompleteMove(bool cleanLanding)
    {
        if (!m_moveActive || m_activeMove == TrickMoveType.None)
        {
            return 0;
        }
        TrickMoveType move = m_activeMove;
        m_moveActive = false;
        m_activeMove = TrickMoveType.None;

        m_moveAttempts.TryGetValue(move, out int attempts);
        attempts++;
        m_moveAttempts[move] = attempts;

        float accuracy = cleanLanding ? 1f : SloppyLandingAccuracy;
        float repeat = attempts > FullScoreAttempts ? RepeatPenaltyFactor : 1f;
        int points = Mathf.RoundToInt(BaseStuntPoints(move) * accuracy * repeat);
        m_stuntScore += points;
        return points;
    }

    /// <summary>Attempts recorded for one move so far (0 before the first).</summary>
    public int AttemptsOf(TrickMoveType move)
    {
        return m_moveAttempts.TryGetValue(move, out int attempts) ? attempts : 0;
    }
}
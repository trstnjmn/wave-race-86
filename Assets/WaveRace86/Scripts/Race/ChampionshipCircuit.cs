// Wave Race 86 — championship circuit runner (OpenSpec task 6.4).
//
// Binding from openspec/changes/build-wave-race-86/specs/game-modes/spec.md
// "Championship circuit": "Championship SHALL run a multi-race circuit of
// 6/7/8 courses (Normal/Hard/Expert) with 4 racers, award points per race and
// end the circuit when advancement points are not met." Scenario "Complete a
// circuit": meeting the final round's point threshold shows the circuit ranking
// and unlocks the next difficulty. specs/game-shell-and-flow "Scene flow and
// state cleanup": returning to the menu abandons the circuit — the circuit
// lives only as long as its instance (no scene restore).
//
// Pure C# rules (design.md Decision 3 pattern, like Scoring/RaceState): the
// Race scene driver feeds one finish order per round; all points, advancement
// and tie-break logic lives here and is exercised headlessly by
// WaveRace86SelfTest. Points forward to Scoring.PointsForFinish /
// Scoring.ShouldAdvance / Scoring.ResolveTie (single source of truth, task
// 2.2); circuits forward to CourseLibrary (task 4.1: Normal 6 / Hard 7 /
// Expert 8 rounds). The unlock on clear goes through OptionsStore.UnlockNext
// (task 6.4 persistence: "Restart after unlock" — Hard still selectable after
// relaunch). Assumptions: design/assumptions-log.md task 6.4.

using System;
using System.Collections.Generic;
using WaveRace86; // RiderDefinition, CourseLibrary

/// <summary>
/// One championship circuit run: the course sequence for the chosen difficulty,
/// the 4-racer points table, per-round advancement and the final ranking.
/// Deterministic and headless-testable; no MonoBehaviour, no Unity state.
/// </summary>
public sealed class ChampionshipCircuit
{
    /// <summary>Racers per circuit (spec "with 4 racers"; the player plus three
    /// AI opponents — research-log 6.4, WR64 manual: "three computer controlled
    /// opponents").</summary>
    public const int RacerCount = RiderDefinition.RiderCount; // 4

    private readonly RaceDifficulty m_difficulty;
    private readonly int m_playerRacerId;
    private readonly List<int> m_racerIds = new List<int>();
    private readonly Dictionary<int, int> m_points = new Dictionary<int, int>();
    private readonly List<int[]> m_finishOrders = new List<int[]>();
    private readonly OptionsStore m_options; // optional; unlock persistence
    private int m_roundsCompleted;
    private bool m_eliminated;

    /// <param name="difficulty">Circuit difficulty: selects the 6/7/8-course
    /// sequence and the advancement table.</param>
    /// <param name="playerRacerId">The player's racer id; must be in the
    /// roster.</param>
    /// <param name="options">Optional options store: on a cleared circuit the
    /// next difficulty is unlocked and persisted (spec scenario "Complete a
    /// circuit"). Null keeps the circuit pure (no persistence).</param>
    /// <param name="roster">The 4 racers; defaults to
    /// <see cref="RiderDefinition.DefaultRoster"/> (design/assumptions-log.md
    /// task 6.4 — no RiderRoster class exists, the roster is the rider list).</param>
    /// <exception cref="ArgumentException">The roster does not hold exactly
    /// <see cref="RacerCount"/> riders or lacks the player.</exception>
    public ChampionshipCircuit(RaceDifficulty difficulty, int playerRacerId,
        OptionsStore options = null, IReadOnlyList<RiderDefinition> roster = null)
    {
        IReadOnlyList<RiderDefinition> riders = roster ?? RiderDefinition.DefaultRoster;
        if (riders == null || riders.Count != RacerCount)
        {
            throw new ArgumentException(
                $"Championship circuit needs exactly {RacerCount} racers.",
                nameof(roster));
        }

        bool playerFound = false;
        foreach (RiderDefinition rider in riders)
        {
            if (m_points.ContainsKey(rider.RiderId))
            {
                throw new ArgumentException("Duplicate rider id in roster.", nameof(roster));
            }
            m_racerIds.Add(rider.RiderId);
            m_points[rider.RiderId] = 0;
            if (rider.RiderId == playerRacerId)
            {
                playerFound = true;
            }
        }

        if (!playerFound)
        {
            throw new ArgumentException(
                $"Racer {playerRacerId} is not in the roster.", nameof(playerRacerId));
        }

        m_difficulty = difficulty;
        m_playerRacerId = playerRacerId;
        m_options = options;
    }

    /// <summary>The circuit's difficulty (Normal 6 / Hard 7 / Expert 8 rounds).</summary>
    public RaceDifficulty Difficulty => m_difficulty;

    /// <summary>
    /// The course orientation this circuit's courses run in (design.md Decision
    /// 11, task 6.9; spec "Orientation availability and records"): Expert runs
    /// all 8 courses Reversed — WR64's Reverse difficulty is "Expert with the
    /// tracks oriented backwards" (research-log 6.9) — every other difficulty
    /// runs Standard. The player's options orientation applies to Time Trials /
    /// 2P VS only and never overrides the Expert circuit.
    /// </summary>
    public CourseVariant Variant => VariantFor(m_difficulty);

    /// <summary>The orientation variant a difficulty runs its courses in
    /// (static rule shared with the course instantiation and the self-tests).</summary>
    public static CourseVariant VariantFor(RaceDifficulty difficulty)
    {
        return difficulty == RaceDifficulty.Expert
            ? CourseVariant.Reversed
            : CourseVariant.Standard;
    }

    /// <summary>The player's racer id.</summary>
    public int PlayerRacerId => m_playerRacerId;

    /// <summary>All racer ids (roster order).</summary>
    public IReadOnlyList<int> RacerIds => m_racerIds;

    /// <summary>The course sequence of this difficulty, in race order
    /// (CourseLibrary: Normal 6, Hard 7, Expert 8).</summary>
    public IReadOnlyList<string> CourseIds => CoursesFor(m_difficulty);

    /// <summary>The course of the round about to be run; null when the circuit
    /// is over — including an elimination ("end the circuit when advancement
    /// points are not met": no further course is offered).</summary>
    public string CurrentCourseId
    {
        get
        {
            if (IsOver)
            {
                return null;
            }
            IReadOnlyList<string> courses = CourseIds;
            return m_roundsCompleted < courses.Count ? courses[m_roundsCompleted] : null;
        }
    }

    /// <summary>Rounds completed so far.</summary>
    public int RoundsCompleted => m_roundsCompleted;

    /// <summary>The 1-based round about to be run (RoundsCompleted + 1).</summary>
    public int RoundNumber => m_roundsCompleted + 1;

    /// <summary>Total championship points of one racer (0 before any race).</summary>
    public int Points(int racerId)
    {
        return m_points.TryGetValue(racerId, out int points) ? points : 0;
    }

    /// <summary>True when the player missed an advancement threshold: the
    /// circuit ended early (spec "end the circuit when advancement points are
    /// not met").</summary>
    public bool IsEliminated => m_eliminated;

    /// <summary>True when every round ran and the player met the final
    /// threshold — the circuit is cleared and the next difficulty unlocks.</summary>
    public bool IsComplete => !m_eliminated && m_roundsCompleted >= CourseIds.Count;

    /// <summary>True when no more rounds can be run (cleared or eliminated).</summary>
    public bool IsOver => m_eliminated || IsComplete;

    /// <summary>
    /// Feeds one race's finish order (index 0 = crossed the Start/Finish gate
    /// first). Awards <see cref="Scoring.PointsForFinish"/> per position, then
    /// checks the advancement threshold for the round just completed: below it
    /// eliminates the player, after the final round it clears the circuit and
    /// (with an options store) unlocks the next difficulty. Returns false when
    /// the circuit is already over or the order lacks the player — the state
    /// never changes then.
    /// </summary>
    public bool SubmitRaceResult(int[] finishOrder)
    {
        if (IsOver || finishOrder == null
            || Array.IndexOf(finishOrder, m_playerRacerId) < 0)
        {
            return false;
        }

        m_finishOrders.Add((int[])finishOrder.Clone());
        for (int position = 0; position < finishOrder.Length; position++)
        {
            int racerId = finishOrder[position];
            if (m_points.ContainsKey(racerId))
            {
                m_points[racerId] += Scoring.PointsForFinish(position + 1);
            }
        }

        m_roundsCompleted++;
        if (!Scoring.ShouldAdvance(m_difficulty, m_points[m_playerRacerId], m_roundsCompleted))
        {
            m_eliminated = true; // advancement points not met: circuit ends here
        }
        else if (IsComplete && m_options != null)
        {
            // Spec scenario "Complete a circuit": the next difficulty is
            // unlocked (persisted — "Restart after unlock").
            m_options.UnlockNext(m_difficulty);
        }

        return true;
    }

    /// <summary>
    /// The circuit ranking (spec: "the circuit ranking is shown"): racer ids by
    /// total points, descending; points ties are decided by
    /// <see cref="Scoring.ResolveTie"/> using the final race's finish order
    /// (first across the gate wins). Deterministic for equal standings.
    /// </summary>
    public IReadOnlyList<int> Standings()
    {
        List<int> standings = new List<int>();
        List<int> remaining = new List<int>(m_racerIds);
        int[] finalOrder = m_finishOrders.Count > 0
            ? m_finishOrders[m_finishOrders.Count - 1]
            : null;

        while (remaining.Count > 0)
        {
            int bestPoints = int.MinValue;
            foreach (int racerId in remaining)
            {
                bestPoints = Mathf_Max(bestPoints, m_points[racerId]);
            }

            // Take the whole tied group, then order it by the tie-break rule.
            List<int> group = new List<int>();
            foreach (int racerId in remaining)
            {
                if (m_points[racerId] == bestPoints)
                {
                    group.Add(racerId);
                }
            }

            List<int> unresolved = new List<int>(group);
            while (unresolved.Count > 0)
            {
                int winner = Scoring.ResolveTie(unresolved.ToArray(), finalOrder);
                if (winner < 0)
                {
                    break; // defensive: ResolveTie only fails on empty input
                }
                standings.Add(winner);
                unresolved.Remove(winner);
            }

            foreach (int racerId in group)
            {
                remaining.Remove(racerId);
            }
        }

        return standings;
    }

    /// <summary>The course sequence for a difficulty (CourseLibrary, task
    /// 4.1: Normal 6 / Hard 7 / Expert 8; design/course-layouts.md).</summary>
    public static IReadOnlyList<string> CoursesFor(RaceDifficulty difficulty)
    {
        switch (difficulty)
        {
            case RaceDifficulty.Hard:
                return CourseLibrary.HardCircuit;
            case RaceDifficulty.Expert:
                return CourseLibrary.ExpertCircuit;
            default:
                return CourseLibrary.NormalCircuit;
        }
    }

    private static int Mathf_Max(int a, int b)
    {
        return a > b ? a : b;
    }
}
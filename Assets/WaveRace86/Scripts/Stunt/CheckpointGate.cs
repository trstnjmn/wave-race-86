using UnityEngine;

// Wave Race 86 — stunt checkpoint trigger adapter.
//
// design.md Decision 3: StuntRun holds the rules; CheckpointGate sits on one of
// the four course checkpoints (specs/stunt-system/spec.md: "A stunt course
// SHALL be split into 4 sections by checkpoints"). When a watercraft trigger
// overlaps the checkpoint gate, the pass is forwarded to StuntRun.PassCheckpoint,
// which awards the Time Score (5 points per 0.1 s remaining) and resets the
// section clock. The manual is explicit that the gate must be passed *through*
// ("You must pass through the gate to clear the Check Point" — research-log
// 6.5), so the collider spans the course lane. OnTriggerEnter is the thin
// physics entry; ReportCheckpointReached is public so WaveRace86SelfTest can
// feed synthetic events headlessly (task 6.5).

/// <summary>
/// Trigger adapter for one stunt checkpoint: forwards a watercraft pass to the
/// bound <see cref="StuntRun"/>, which scores the remaining time and starts the
/// next section's clock (or ends the run after the last section).
/// </summary>
public class CheckpointGate : MonoBehaviour
{
    [SerializeField] private int m_checkpointIndex;

    private StuntRun m_run;

    /// <summary>Section index of this gate (0-based, 0 … 3 per the spec).</summary>
    public int CheckpointIndex
    {
        get => m_checkpointIndex;
        set => m_checkpointIndex = value;
    }

    /// <summary>Bind the stunt run that receives checkpoint passes
    /// (call before the first pass).</summary>
    public void Bind(StuntRun run)
    {
        m_run = run;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(Constants.WatercraftTag))
        {
            ReportCheckpointReached();
        }
    }

    /// <summary>
    /// Feed a checkpoint pass (headless entry point): ignored when no run is
    /// bound; the run itself ignores passes after the run ended.
    /// </summary>
    public void ReportCheckpointReached()
    {
        m_run?.PassCheckpoint();
    }
}
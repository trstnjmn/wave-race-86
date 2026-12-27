using UnityEngine;

// Wave Race 86 — stunt ring trigger adapter.
//
// design.md Decision 3: StuntRun holds the rules; RingGate sits on one course
// ring (specs/stunt-system/spec.md: "Passing through a ring SHALL award 50
// points, consecutive rings add a further 50 points per ring, and a missed
// ring MUST reset the consecutive bonus to 50"). A watercraft overlap forwards
// the pass to StuntRun.PassRing (chain +50); the course driver reports a missed
// ring when the rider leaves the section without this ring's trigger, via
// ReportRingMissed (chain reset). The manual notes some rings are submerged and
// reachable only via a dive (research-log 6.5) — that is level design, not
// scoring, so the adapter treats every overlap alike. OnTriggerEnter is the
// thin physics entry; the Report* methods are public so WaveRace86SelfTest can
// feed synthetic events headlessly (task 6.5).

/// <summary>
/// Trigger adapter for one stunt ring: forwards passes and misses to the bound
/// <see cref="StuntRun"/>, which maintains the 50/+50 consecutive-ring chain.
/// </summary>
public class RingGate : MonoBehaviour
{
    private StuntRun m_run;

    /// <summary>Bind the stunt run that receives ring events
    /// (call before the first pass).</summary>
    public void Bind(StuntRun run)
    {
        m_run = run;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(Constants.WatercraftTag))
        {
            ReportRingPassed();
        }
    }

    /// <summary>
    /// Feed a ring pass (headless entry point): the run awards 50 + 50 per
    /// consecutive ring; ignored when no run is bound or the run ended.
    /// </summary>
    public void ReportRingPassed()
    {
        m_run?.PassRing();
    }

    /// <summary>
    /// Feed a missed ring (the rider left the section without triggering this
    /// ring): resets the consecutive chain to the 50-point base.
    /// </summary>
    public void ReportRingMissed()
    {
        m_run?.MissRing();
    }
}
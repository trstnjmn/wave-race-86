#!/usr/bin/env bash
# Wave Race 86 — AppImage smoke test (OpenSpec task 7.2).
#
# Binding sources:
#   * openspec/changes/build-wave-race-86/tasks.md task 7.2: launch with a
#     timeout, grep the log for the title-screen readiness marker and no
#     exceptions.
#   * specs/build-and-release/spec.md "AppImage smoke test": the packaged
#     AppImage MUST start and reach the title screen, with a clean log file
#     as evidence.
#
# The readiness marker "WaveRace86: title screen ready" is logged by
# MenuController.Start() (Title role, Boot.unity) once the title screen is
# up — the same headless evidence style as the rest of the project.
#
# Exit codes:
#   0  marker found, no exceptions (log kept at $LOG as evidence)
#   1  marker missing or exception(s) found
#   0  + explicit WARNING when the AppImage is missing/not executable
#      (design.md Risks: "smoke test is skipped with an explicit warning,
#      not silently")
set -uo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
APPIMAGE="${1:-$REPO_ROOT/Builds/WaveRace86-x86_64.AppImage}"
MARKER="WaveRace86: title screen ready"
TIMEOUT_SECS="${SMOKE_TIMEOUT_SECS:-90}"
LOG="${SMOKE_LOG:-/tmp/opencode/wr86-appimage-smoke.log}"

if [ ! -f "$APPIMAGE" ]; then
    echo "WARNING: $APPIMAGE not found — AppImage smoke test skipped."
    echo "         Build it first: tools/build-appimage.sh (tasks 7.1/7.2)."
    exit 0
fi
if [ ! -x "$APPIMAGE" ]; then
    echo "WARNING: $APPIMAGE is not executable — AppImage smoke test skipped."
    echo "         Fix: chmod +x '$APPIMAGE' or re-run tools/build-appimage.sh."
    exit 0
fi

mkdir -p "$(dirname "$LOG")"
: > "$LOG"

# Headless launch: -batchmode -nographics keeps the run display/GPU-free;
# scene loading and MenuController.Start() still run, so the marker is valid
# evidence. The player stays alive in batchmode, so the polling deadline is
# the timeout (task: "launch with timeout").
echo "Launching $APPIMAGE (headless, timeout ${TIMEOUT_SECS}s, log: $LOG) ..."
"$APPIMAGE" -batchmode -nographics -logFile "$LOG" >/dev/null 2>&1 &
PID=$!

deadline=$(( $(date +%s) + TIMEOUT_SECS ))
ready=0
while [ "$(date +%s)" -lt "$deadline" ]; do
    if ! kill -0 "$PID" 2>/dev/null; then
        break  # player exited on its own (crash/quit) — the log decides
    fi
    if grep -qF "$MARKER" "$LOG" 2>/dev/null; then
        ready=1
        break
    fi
    sleep 1
done

# Stop the player: TERM, grace period, then KILL; reap either way.
if kill -0 "$PID" 2>/dev/null; then
    kill -TERM "$PID" 2>/dev/null || true
    for _ in 1 2 3 4 5 6 7 8 9 10; do
        kill -0 "$PID" 2>/dev/null || break
        sleep 1
    done
    kill -KILL "$PID" 2>/dev/null || true
fi
wait "$PID" 2>/dev/null || true

# Re-check the marker after shutdown (Unity flushes the log on exit).
if [ "$ready" -ne 1 ] && ! grep -qF "$MARKER" "$LOG" 2>/dev/null; then
    echo "FAIL: title-screen readiness marker '$MARKER' not found in $LOG"
    echo "--- last 20 log lines ---"
    tail -n 20 "$LOG" 2>/dev/null || true
    exit 1
fi

# Spec: "no unhandled exceptions". Unity logs exception type names with the
# capitalised 'Exception' suffix (e.g. "NullReferenceException: ..."); the
# game's own caught-exception warnings do not contain that token.
if grep -q "Exception" "$LOG" 2>/dev/null; then
    echo "FAIL: exception(s) found in $LOG:"
    grep -n "Exception" "$LOG" | head -n 5
    exit 1
fi

echo "OK: AppImage reached the title screen (marker '$MARKER'); log clean."
echo "Log kept at: $LOG"
exit 0
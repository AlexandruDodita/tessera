#!/usr/bin/env bash
# Claude Code Stop hook. If an agent edited code since the last green check, run scripts/check.sh.
# A failure blocks the stop (exit 2; stderr goes back to the agent). After 3 blocked stops in a row
# the stop is allowed with a warning, so a genuine blocker cannot loop forever.
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
gitdir="$(git -C "$root" rev-parse --absolute-git-dir)"
marker="$gitdir/tessera-agent-edited"
counter="$gitdir/tessera-check-blocked"
max_blocked=3

[[ -e "$marker" ]] || exit 0

if output="$("$root/scripts/check.sh" 2>&1)"; then
    rm -f "$marker" "$counter"
    exit 0
fi

blocked="$(cat "$counter" 2>/dev/null || echo 0)"
if ((blocked >= max_blocked)); then
    rm -f "$counter"
    {
        echo "WARNING: scripts/check.sh is STILL FAILING after $max_blocked blocked stops. Stopping anyway."
        echo "Report the blocker to the user; the task is not done."
        tail -n 40 <<<"$output"
    } >&2
    exit 0
fi

echo $((blocked + 1)) >"$counter"
{
    echo "scripts/check.sh failed (blocked stop $((blocked + 1)) of $max_blocked). Fix it before finishing:"
    tail -n 40 <<<"$output"
} >&2
exit 2

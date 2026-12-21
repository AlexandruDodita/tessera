#!/usr/bin/env bash
# Claude Code PostToolUse hook (Edit/Write/MultiEdit/NotebookEdit). Reads the hook JSON on stdin.
# Edits to code, tests, shaders, scripts or build files leave a marker so the Stop hook runs scripts/check.sh.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
marker="$(git -C "$root" rev-parse --absolute-git-dir)/tessera-agent-edited"

if ! command -v jq >/dev/null; then
    touch "$marker" # Can't read the path: assume it matters.
    exit 0
fi
path="$(jq -r '.tool_input.file_path // .tool_input.notebook_path // empty')"

case "$path" in
    "$root"/*) rel="${path#"$root"/}" ;;
    *) exit 0 ;;
esac
case "$rel" in
    src/* | tests/* | shaders/* | scripts/* | *.csproj | *.props | *.targets | *.slnx | global.json | .editorconfig) touch "$marker" ;;
esac

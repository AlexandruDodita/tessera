#!/usr/bin/env bash
# Fast gate: Debug build (warnings are errors; also compiles shaders, see src/Tessera.App/Shaders.targets)
# and tests except [Trait("Task", ...)] ones. Exits non-zero on the first failure.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
if ! command -v dotnet >/dev/null; then
    export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
fi

log="$(mktemp)"
trap 'rm -f "$log"' EXIT
start=$SECONDS

# Runs a step quietly; on failure prints its output and stops.
step() {
    local name="$1"
    shift
    if "$@" >"$log" 2>&1; then
        return 0
    fi
    cat "$log"
    echo "check.sh: FAIL ($name) after $((SECONDS - start)) s"
    exit 1
}

step build dotnet build Tessera.slnx -c Debug -nologo -v q -tl:off "-clp:NoSummary;ErrorsOnly"
echo "build:   ok"

# Exit code 8 means a test project had only Task-tagged tests, so nothing ran there.
step tests dotnet test --solution Tessera.slnx -c Debug --no-build --no-progress --no-ansi \
    --filter-not-trait "Task=*" --ignore-exit-code 8
echo "tests:   $(grep -oE 'succeeded: [0-9]+' "$log" | tail -1 | grep -oE '[0-9]+') passed"

echo "shaders: $(find artifacts/linux/bin/Tessera.App/debug/shaders -name '*.spv' 2>/dev/null | wc -l) SPIR-V files"

echo "check.sh: PASS in $((SECONDS - start)) s"

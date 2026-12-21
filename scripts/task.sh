#!/usr/bin/env bash
# Runs one task's tests, the ones tagged [Trait("Task", "<id>")], with short readable output.
# Usage: scripts/task.sh 003
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
if ! command -v dotnet >/dev/null; then
    export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
fi

[[ "${1:-}" =~ ^[0-9]+$ ]] || { echo "usage: scripts/task.sh <task number>, e.g. scripts/task.sh 003"; exit 2; }
id="$(printf '%03d' "$((10#$1))")"

mapfile -t projects < <(grep -rlE --include='*.cs' "Trait\(\"Task\", \"$id\"\)" tests | cut -d/ -f1-2 | sort -u)
if (( ${#projects[@]} == 0 )); then
    echo "No tests tagged [Trait(\"Task\", \"$id\")] under tests/. Finished tasks drop the tag; their tests run in scripts/check.sh."
    exit 1
fi

status=0
for project in "${projects[@]}"; do
    if ! log="$(dotnet build "$project" -c Debug -nologo -v q -tl:off "-clp:NoSummary;ErrorsOnly" 2>&1)"; then
        sed "s#$root/##g" <<<"$log"
        echo "task.sh: $project does not build, fix the errors above first."
        exit 1
    fi

    # One line per test (name, result, details joined by \x1e), sorted: passes first, then failures.
    dotnet test --project "$project" -c Debug --no-build --filter-trait "Task=$id" --no-ansi --progress off --output Detailed 2>&1 |
        awk -v root="$root/" '
            function flush() { if (name != "") print name "\t" result "\t" body; name = "" }
            /^(passed|failed|skipped) / {
                flush()
                result = $1 == "passed" ? "PASS" : $1 == "failed" ? "FAIL" : "SKIP"
                name = substr($0, length($1) + 2)
                sub(/ \([0-9][^()]*\)$/, "", name)
                paren = index(name, "(")
                head = paren ? substr(name, 1, paren - 1) : name
                sub(/.*\./, "", head)
                name = head (paren ? substr(name, paren) : "")
                body = ""
                next
            }
            name == "" || /^[^ ]/ { flush(); next }
            /^ +from / { next }
            /^ +at / {
                if (index($0, root) == 0) next
                line = substr($0, index($0, root) + length(root))
                body = body "\x1e" "at " line
                next
            }
            {
                line = $0
                sub(/^ +/, "", line)
                sub(/^Xunit\.MicrosoftTestingPlatform\.XunitException: /, "", line)
                sub(/^Assert\.Fail\(\) Failure: /, "", line)
                body = body "\x1e" line
            }
            END { flush() }' |
        LC_ALL=C sort -t $'\t' -k2,2r -k1,1 |
        awk -F '\t' -v id="$id" '
            { n++; if ($2 == "PASS") passed++; print $2 "  " $1; k = split($3, lines, "\x1e"); for (i = 2; i <= k; i++) print "      " lines[i] }
            END {
                if (n == 0) { print "Task " id ": no tests ran."; exit 1 }
                print ""
                print "Task " id ": " passed + 0 " of " n " tests pass."
            }' || status=1
done

if (( status == 0 )); then
    echo "All green. Check \"Done when\" in $(ls docs/tasks/"$id"-*.md 2>/dev/null | head -1 || echo "the task's brief")."
fi
exit "$status"

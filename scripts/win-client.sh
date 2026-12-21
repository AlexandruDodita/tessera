#!/usr/bin/env bash
# Publishes the app self-contained for win-x64 (Debug, or $CONFIGURATION) into %TEMP%\tessera on Windows
# and runs it there on the real GPU through WSL interop. Arguments go to the app.
# Windows runs have no Vulkan validation layers (the SDK lives in WSL only).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
if ! command -v dotnet >/dev/null; then
    export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
fi

# cmd.exe refuses to start in a WSL directory.
win_temp="$(cd /mnt/c && cmd.exe /d /c 'echo %TEMP%' | tr -d '\r')"
[[ -n "$win_temp" ]] || { echo "Could not read the Windows %TEMP% folder." >&2; exit 1; }
out="$(wslpath -u "$win_temp")/tessera/win-x64"
# Start clean so files from earlier publishes never linger next to the exe.
rm -rf "$out"

if ! build_log="$(dotnet publish "$root/src/Tessera.App" -c "${CONFIGURATION:-Debug}" -r win-x64 --self-contained \
    -nologo -v q -tl:off "-clp:NoSummary;ErrorsOnly" -o "$out" 2>&1)"; then
    echo "$build_log"
    exit 1
fi

cd "$out"
exec ./Tessera.App.exe "$@"

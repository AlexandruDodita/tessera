#!/usr/bin/env bash
# Builds the app (Debug) and runs it on Linux with the validation layer from .deps. Arguments go to the app.
# Under WSL the window goes through WSLg and Vulkan is forced to lavapipe (Mesa's CPU driver),
# because WSL's GPU Vulkan driver (dozen) is not conformant. Native Linux uses the real GPU.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
if ! command -v dotnet >/dev/null; then
    export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
fi

if ! build_log="$(dotnet build "$root/src/Tessera.App" -c Debug -nologo -v q -tl:off "-clp:NoSummary;ErrorsOnly" 2>&1)"; then
    echo "$build_log"
    exit 1
fi

if [[ -n "${WSL_DISTRO_NAME:-}" ]]; then
    export VK_DRIVER_FILES=/usr/share/vulkan/icd.d/lvp_icd.json VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json
fi
export VK_ADD_LAYER_PATH="$root/.deps/vulkan/current/x86_64/share/vulkan/explicit_layer.d"
exec dotnet "$root/artifacts/linux/bin/Tessera.App/debug/Tessera.App.dll" "$@"

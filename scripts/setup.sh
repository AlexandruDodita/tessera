#!/usr/bin/env bash
# One-time setup, safe to re-run, no sudo: .NET SDK (pinned by global.json) into ~/.dotnet,
# Vulkan SDK (slangc, validation layers) into .deps/, Python tools venv in tools/py.
# --shell-rc also adds DOTNET_ROOT and PATH to ~/.bashrc and ~/.profile if absent.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
vk_version=1.4.370.0
vk_sha256=bb620dd5874ca198e07aebaff9a5824af6dc15074927dc93c43dc525bf42fdc4
dotnet_dir="$HOME/.dotnet"
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1

sdk_version="$(sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' "$root/global.json")"
if [[ -x "$dotnet_dir/dotnet" ]] && "$dotnet_dir/dotnet" --list-sdks | grep -q "^$sdk_version "; then
    echo ".NET SDK $sdk_version: already installed"
else
    installer="$(mktemp)"
    curl -sSfL https://dot.net/v1/dotnet-install.sh -o "$installer"
    bash "$installer" --version "$sdk_version" --install-dir "$dotnet_dir" --no-path
    rm -f "$installer"
fi

rc_lines='export DOTNET_ROOT="$HOME/.dotnet"
case ":$PATH:" in *":$DOTNET_ROOT:"*) ;; *) export PATH="$DOTNET_ROOT:$PATH" ;; esac'
if [[ "${1:-}" == --shell-rc ]]; then
    for rc in "$HOME/.bashrc" "$HOME/.profile"; do
        if grep -q 'DOTNET_ROOT=' "$rc" 2>/dev/null; then
            echo "$rc: DOTNET_ROOT already set, left unchanged"
        else
            printf '\n# .NET SDK (added by tessera scripts/setup.sh)\n%s\n' "$rc_lines" >> "$rc"
            echo "$rc: added DOTNET_ROOT and PATH (open a new shell to pick them up)"
        fi
    done
elif ! grep -q 'DOTNET_ROOT=' "$HOME/.bashrc" 2>/dev/null; then
    echo "dotnet is not on PATH in new shells. Run 'scripts/setup.sh --shell-rc' to add to ~/.bashrc and ~/.profile:"
    echo "$rc_lines"
fi

vk_dir="$root/.deps/vulkan"
if [[ -x "$vk_dir/$vk_version/x86_64/bin/slangc" ]]; then
    echo "Vulkan SDK $vk_version: already installed"
else
    tarball="$root/.deps/vulkansdk-linux-x86_64-$vk_version.tar.xz"
    mkdir -p "$vk_dir"
    curl -sSfL "https://sdk.lunarg.com/sdk/download/$vk_version/linux/vulkansdk-linux-x86_64-$vk_version.tar.xz" -o "$tarball"
    echo "$vk_sha256  $tarball" | sha256sum -c --quiet
    tar -xJf "$tarball" -C "$vk_dir"
    rm -f "$tarball"
    echo "Vulkan SDK $vk_version: installed to $vk_dir/$vk_version"
fi
ln -sfn "$vk_version" "$vk_dir/current"

uv sync --project "$root/tools/py" --managed-python --locked --quiet
echo "Python tools: $(uv run --project "$root/tools/py" --managed-python python --version)"

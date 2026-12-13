#!/bin/bash
set -euo pipefail

# Only run in Claude Code remote/cloud environments
if [ "${CLAUDE_CODE_REMOTE:-}" != "true" ]; then
  exit 0
fi

# Install the .NET 11 SDK via apt unless an 11.x SDK is already present. Any other SDK, such as a .NET 10
# one already in the image, cannot build this repository, so the presence of `dotnet` alone is not enough.
# Per Microsoft's "Install .NET on Ubuntu", dotnet-sdk-11.0 is in Ubuntu's own feed only from 26.10;
# 22.04, 24.04 and 26.04 take it from the backports PPA.
installed_sdks="$(dotnet --list-sdks 2>/dev/null || true)"
if ! grep -q '^11\.' <<<"$installed_sdks"; then
  echo "[session-start] Installing .NET 11 SDK via apt..."
  apt-get update -qq
  if ! apt-cache show dotnet-sdk-11.0 &>/dev/null; then
    echo "[session-start] dotnet-sdk-11.0 is not in this release's feed; adding ppa:dotnet/backports..."
    apt-get install -y --no-install-recommends software-properties-common
    add-apt-repository -y ppa:dotnet/backports
    apt-get update -qq
  fi
  apt-get install -y --no-install-recommends dotnet-sdk-11.0
else
  echo "[session-start] .NET 11 SDK already available: $(dotnet --version)"
fi

# Install dotnet-script for running .csx scripts (idempotent)
if ! dotnet tool list -g 2>/dev/null | grep -q dotnet-script; then
  echo "[session-start] Installing dotnet-script..."
  dotnet tool install -g dotnet-script
else
  echo "[session-start] dotnet-script already installed"
fi

# Ensure global tools are on PATH for this session
if [ -n "${CLAUDE_ENV_FILE:-}" ]; then
  echo "export PATH=\"\$HOME/.dotnet/tools:\$PATH\"" >> "$CLAUDE_ENV_FILE"
fi

echo "[session-start] .NET environment ready"
dotnet --version

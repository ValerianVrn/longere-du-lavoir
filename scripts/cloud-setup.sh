#!/usr/bin/env bash
# Setup script for the Claude Code cloud environment.
# Paste the CONTENTS of this file into the environment settings: the setup script runs before
# the repo is cloned, so calling scripts/cloud-setup.sh from there fails.
# It doesn't start Docker (background processes don't carry over into the session): see CLAUDE.md.
# Runs as root before the session starts. It must finish within five minutes and always exit 0:
# a failed step is logged, and the session reports the missing tool.
# Needs network: Limited + package managers, plus builds.dotnet.microsoft.com, cdn.functions.azure.com,
# mcr.microsoft.com and *.data.mcr.microsoft.com (Cosmos emulator image).
set -u

log() { echo "[cloud-setup] $*"; }

# .NET 10 SDK (not in the default image).
if ! command -v dotnet >/dev/null 2>&1 || ! dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
  if curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh \
    && bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet >/tmp/dotnet-install.log 2>&1; then
    ln -sf /usr/share/dotnet/dotnet /usr/local/bin/dotnet
    echo 'export DOTNET_ROOT=/usr/share/dotnet' > /etc/profile.d/dotnet.sh
  else
    log ".NET SDK install FAILED (see /tmp/dotnet-install.log)"
  fi
fi

# Azure Functions Core Tools v4 (used by swa start). Microsoft apt repo first, npm as fallback.
if ! command -v func >/dev/null 2>&1; then
  . /etc/os-release
  if curl -fsSL "https://packages.microsoft.com/config/ubuntu/${VERSION_ID}/packages-microsoft-prod.deb" -o /tmp/packages-microsoft-prod.deb \
    && dpkg -i /tmp/packages-microsoft-prod.deb >/dev/null \
    && apt-get update -qq \
    && apt-get install -y -qq azure-functions-core-tools-4 >/dev/null; then
    :
  elif npm install -g azure-functions-core-tools@4 --unsafe-perm true >/tmp/func-install.log 2>&1; then
    :
  else
    log "Azure Functions Core Tools install FAILED (see /tmp/func-install.log)"
  fi
fi

log "dotnet: $(dotnet --version 2>/dev/null || echo missing)"
log "func:   $(func --version 2>/dev/null || echo missing)"
log "node:   $(node --version 2>/dev/null || echo missing)"
log "docker: $(docker --version 2>/dev/null || echo missing)"
exit 0

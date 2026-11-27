#!/usr/bin/env bash
#
# Antigravity Hub Uninstaller for macOS
#
set -euo pipefail

HUB_APP="/Applications/Antigravity Hub.app"
LAUNCH_PLIST="$HOME/Library/LaunchAgents/com.antigravity.hub.app.plist"

echo "==> Stopping Antigravity Hub..."
pkill -x "AntigravityHub" 2>/dev/null || true

if [[ -f "$LAUNCH_PLIST" ]]; then
    rm -f "$LAUNCH_PLIST"
    echo "  ✓ Removed LaunchAgent ($LAUNCH_PLIST)"
fi

echo "==> Removing $HUB_APP..."
if [[ -d "$HUB_APP" ]]; then
    rm -rf "$HUB_APP"
    echo "  ✓ Removed $HUB_APP"
else
    echo "  ✓ $HUB_APP not found."
fi

echo "🎉 Antigravity Hub uninstalled cleanly."

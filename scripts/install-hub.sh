#!/usr/bin/env bash
#
# Antigravity Hub (Menu Bar Control Center + Floating HUD) Installer for macOS
# Compiles the native SwiftUI Command Center app into /Applications/Antigravity Hub.app.
#
set -euo pipefail

echo "============================================================"
echo "   Antigravity Hub — Command Center & HUD Installer"
echo "============================================================"

if [[ "$(uname)" != "Darwin" ]]; then
    echo "❌ Error: This app is only supported on macOS."
    exit 1
fi

if ! command -v swiftc >/dev/null 2>&1; then
    echo "❌ Error: Swift compiler (swiftc) not found."
    echo "Please install Xcode Command Line Tools: xcode-select --install"
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
HUB_SRC_DIR="$PROJECT_ROOT/hub"
APP_SOURCE="/Applications/Antigravity.app"
HUB_APP="/Applications/Antigravity Hub.app"
BUNDLE_ID="com.antigravity.hub.app"

# Stop existing Hub if running
pkill -x "AntigravityHub" 2>/dev/null || true
sleep 0.4

echo "==> Step 1: Compiling native SwiftUI Antigravity Hub..."
rm -rf "$HUB_APP"
mkdir -p "$HUB_APP/Contents/MacOS"
mkdir -p "$HUB_APP/Contents/Resources"

ARCH="$(uname -m)"
swiftc -O \
    -parse-as-library \
    -target "${ARCH}-apple-macosx14.0" \
    -framework Cocoa \
    -framework SwiftUI \
    -framework Combine \
    -framework UserNotifications \
    "$HUB_SRC_DIR/Models.swift" \
    "$HUB_SRC_DIR/LaunchAgentManager.swift" \
    "$HUB_SRC_DIR/SettingsStore.swift" \
    "$HUB_SRC_DIR/TokenMonitor.swift" \
    "$HUB_SRC_DIR/OfficialQuotaFetcher.swift" \
    "$HUB_SRC_DIR/ProcessTracker.swift" \
    "$HUB_SRC_DIR/HandoverExtractor.swift" \
    "$HUB_SRC_DIR/HubViewModel.swift" \
    "$HUB_SRC_DIR/ReportCardExporter.swift" \
    "$HUB_SRC_DIR/ControlCenterView.swift" \
    "$HUB_SRC_DIR/FloatingHUDView.swift" \
    "$HUB_SRC_DIR/AntigravityHubApp.swift" \
    -o "$HUB_APP/Contents/MacOS/AntigravityHub"

echo "  ✓ Compiled native binary: $HUB_APP/Contents/MacOS/AntigravityHub"

echo "==> Step 2: Writing Info.plist & app bundle resources..."
cat << EOF > "$HUB_APP/Contents/Info.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleExecutable</key>
    <string>AntigravityHub</string>
    <key>CFBundleIconFile</key>
    <string>icon</string>
    <key>CFBundleIdentifier</key>
    <string>$BUNDLE_ID</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>Antigravity Hub</string>
    <key>CFBundleDisplayName</key>
    <string>Antigravity Hub</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.0.0</string>
    <key>CFBundleVersion</key>
    <string>1</string>
    <key>LSMinimumSystemVersion</key>
    <string>14.0</string>
    <key>LSUIElement</key>
    <true/>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
EOF

if [[ -f "$APP_SOURCE/Contents/Resources/icon.icns" ]]; then
    cp "$APP_SOURCE/Contents/Resources/icon.icns" "$HUB_APP/Contents/Resources/icon.icns"
fi

if [[ -f "$HUB_SRC_DIR/Resources/brand-logo-dark.png" ]]; then
    cp "$HUB_SRC_DIR/Resources/brand-logo-dark.png" "$HUB_APP/Contents/Resources/brand-logo-dark.png"
fi

if [[ -f "$PROJECT_ROOT/assets/brand-logo-light.png" ]]; then
    cp "$PROJECT_ROOT/assets/brand-logo-light.png" "$HUB_APP/Contents/Resources/brand-logo-light.png"
fi

if [[ -f "$SCRIPT_DIR/install-instance.sh" ]]; then
    cp "$SCRIPT_DIR/install-instance.sh" "$HUB_APP/Contents/Resources/install-instance.sh"
    chmod +x "$HUB_APP/Contents/Resources/install-instance.sh"
fi

if [[ -f "$SCRIPT_DIR/uninstall-instance.sh" ]]; then
    cp "$SCRIPT_DIR/uninstall-instance.sh" "$HUB_APP/Contents/Resources/uninstall-instance.sh"
    chmod +x "$HUB_APP/Contents/Resources/uninstall-instance.sh"
fi

codesign --force --deep --sign - "$HUB_APP" >/dev/null 2>&1 || true
touch "$HUB_APP"
echo "  ✓ Built & signed: $HUB_APP"
echo "============================================================"
echo "🎉 Antigravity Hub Installed!"
echo "Launch with: open -a \"Antigravity Hub\""
echo "============================================================"

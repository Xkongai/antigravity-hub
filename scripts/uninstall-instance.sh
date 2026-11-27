#!/usr/bin/env bash
#
# Universal N-Account Sandbox Uninstaller for Google Antigravity on macOS
# Usage: ./scripts/uninstall-instance.sh --id pro2 --name "Antigravity Pro 2"
#
set -euo pipefail

INSTANCE_ID="pro2"
INSTANCE_NAME="Antigravity Pro 2"

while [[ $# -gt 0 ]]; do
    case "$1" in
        --id)
            INSTANCE_ID="$2"
            shift 2
            ;;
        --name)
            INSTANCE_NAME="$2"
            shift 2
            ;;
        *)
            echo "❌ Unknown argument: $1"
            exit 1
            ;;
    esac
done

APP_TARGET="/Applications/${INSTANCE_NAME}.app"
SANDBOX_HOME="$HOME/.antigravity-${INSTANCE_ID}-home"
KEYCHAIN_PATH="$SANDBOX_HOME/Library/Keychains/login.keychain-db"

echo "==> Stopping processes for $INSTANCE_NAME..."
pkill -f "antigravity-${INSTANCE_ID}-home" 2>/dev/null || true

echo "==> Removing $APP_TARGET..."
rm -rf "$APP_TARGET"

echo "==> Removing $INSTANCE_NAME from Dock..."
INSTANCE_NAME_ENV="$INSTANCE_NAME" python3 -c "
import os, subprocess, plistlib, urllib.parse
name = os.environ['INSTANCE_NAME_ENV']
encoded = urllib.parse.quote(name + '.app')
try:
    res = subprocess.run(['defaults', 'export', 'com.apple.dock', '-'], stdout=subprocess.PIPE, check=True)
    dock = plistlib.loads(res.stdout)
    apps = dock.get('persistent-apps', [])
    new_apps = [
        a for a in apps
        if a.get('tile-data', {}).get('file-label', '').lower() != name.lower()
        and encoded not in a.get('tile-data', {}).get('file-data', {}).get('_CFURLString', '')
    ]
    if len(new_apps) != len(apps):
        dock['persistent-apps'] = new_apps
        subprocess.run(['defaults', 'import', 'com.apple.dock', '-'], input=plistlib.dumps(dock), check=True)
        subprocess.run(['killall', 'Dock'], check=True)
        print(f'  ✓ Removed {name} from Dock.')
except Exception as e:
    print(f'  ⚠️ Could not update Dock ({e}).')
"

read -p "Permanently delete sandbox profile & isolated keychain ($SANDBOX_HOME)? (y/N): " -r choice
if [[ "$choice" =~ ^[Yy]$ ]]; then
    [[ -f "$KEYCHAIN_PATH" ]] && security delete-keychain "$KEYCHAIN_PATH" 2>/dev/null || true
    rm -rf "$SANDBOX_HOME"
    echo "  ✓ Deleted $SANDBOX_HOME"
else
    [[ -f "$KEYCHAIN_PATH" ]] && security lock-keychain "$KEYCHAIN_PATH" 2>/dev/null || true
    echo "  ✓ Kept $SANDBOX_HOME (keychain locked)."
fi
echo "🎉 Uninstallation complete!"

#!/usr/bin/env bash
#
# Universal N-Account Sandbox Installer for Google Antigravity on macOS
# Usage:
#   ./scripts/install-instance.sh --id pro2 --name "Antigravity Pro 2"
#   ./scripts/install-instance.sh --id ultra --name "Antigravity Ultra"
#   ./scripts/install-instance.sh --id work --name "Antigravity Work"
#
set -euo pipefail

INSTANCE_ID="pro2"
INSTANCE_NAME="Antigravity Pro 2"
ADD_TO_DOCK=1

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
        --no-dock)
            ADD_TO_DOCK=0
            shift 1
            ;;
        -h|--help)
            echo "Usage: $0 --id <slug> --name \"<App Display Name>\" [--no-dock]"
            echo "Example: $0 --id ultra --name \"Antigravity Ultra\""
            exit 0
            ;;
        *)
            echo "❌ Unknown argument: $1"
            exit 1
            ;;
    esac
done

# Validate slug: lowercase letters, digits, hyphens only
if [[ ! "$INSTANCE_ID" =~ ^[a-z0-9-]+$ ]]; then
    echo "❌ Error: --id must contain only lowercase letters, numbers, and hyphens (e.g. pro2, ultra, work)."
    exit 1
fi

if [[ "$(uname)" != "Darwin" ]]; then
    echo "❌ Error: Only supported on macOS."
    exit 1
fi

APP_SOURCE="/Applications/Antigravity.app"
APP_TARGET="/Applications/${INSTANCE_NAME}.app"
SANDBOX_HOME="$HOME/.antigravity-${INSTANCE_ID}-home"
KEYCHAIN_PATH="$SANDBOX_HOME/Library/Keychains/login.keychain-db"
KEY_FILE="$SANDBOX_HOME/.keychain_secret"

if [[ ! -d "$APP_SOURCE" ]]; then
    echo "❌ Error: Antigravity is not installed at $APP_SOURCE"
    exit 1
fi

echo "============================================================"
echo "   Installing Sandboxed Instance: $INSTANCE_NAME ($INSTANCE_ID)"
echo "============================================================"

echo "==> Step 1: Creating isolated home sandbox..."
mkdir -p "$SANDBOX_HOME/Library/Keychains"
mkdir -p "$SANDBOX_HOME/Library/Application Support/Antigravity"

ln -sf "$HOME/Desktop" "$SANDBOX_HOME/Desktop"
ln -sf "$HOME/Documents" "$SANDBOX_HOME/Documents"
ln -sf "$HOME/Downloads" "$SANDBOX_HOME/Downloads"
echo "  ✓ Sandbox ready: $SANDBOX_HOME"

echo "==> Step 2: Provisioning 256-bit dynamic Keychain..."
if [[ ! -f "$KEY_FILE" ]]; then
    KEYCHAIN_PASS=$(openssl rand -hex 32)
    echo -n "$KEYCHAIN_PASS" > "$KEY_FILE"
    chmod 600 "$KEY_FILE"
    echo "  ✓ Generated 256-bit secret ($KEY_FILE, chmod 600)"
else
    KEYCHAIN_PASS=$(cat "$KEY_FILE")
    chmod 600 "$KEY_FILE"
fi

if [[ ! -f "$KEYCHAIN_PATH" ]]; then
    security create-keychain -p "$KEYCHAIN_PASS" "$KEYCHAIN_PATH"
    chmod 600 "$KEYCHAIN_PATH"
fi

security unlock-keychain -p "$KEYCHAIN_PASS" "$KEYCHAIN_PATH" 2>/dev/null || true
security set-keychain-settings "$KEYCHAIN_PATH" 2>/dev/null || true
echo "  ✓ Isolated Keychain secured (no-timeout & sleep-lock disabled)"

echo "==> Step 3: Compiling launcher bundle..."
APPLET_SCRIPT="do shell script \"SANDBOX_HOME=\\\"$SANDBOX_HOME\\\"; KEY_FILE=\\\"\$SANDBOX_HOME/.keychain_secret\\\"; KEYCHAIN_PATH=\\\"\$SANDBOX_HOME/Library/Keychains/login.keychain-db\\\"; if [ -f \\\"\$KEY_FILE\\\" ]; then KEYCHAIN_PASS=\$(cat \\\"\$KEY_FILE\\\"); security unlock-keychain -p \\\"\$KEYCHAIN_PASS\\\" \\\"\$KEYCHAIN_PATH\\\" 2>/dev/null; security set-keychain-settings \\\"\$KEYCHAIN_PATH\\\" 2>/dev/null; fi; export HOME=\\\"\$SANDBOX_HOME\\\"; nohup \\\"/Applications/Antigravity.app/Contents/MacOS/Antigravity\\\" --user-data-dir=\\\"\$SANDBOX_HOME/Library/Application Support/Antigravity\\\" >/dev/null 2>&1 &\""

osacompile -e "$APPLET_SCRIPT" -o "$APP_TARGET"

if [[ -f "$APP_SOURCE/Contents/Resources/icon.icns" ]]; then
    cp "$APP_SOURCE/Contents/Resources/icon.icns" "$APP_TARGET/Contents/Resources/applet.icns"
fi
rm -f "$APP_TARGET/Contents/Resources/Assets.car"
touch "$APP_TARGET"
echo "  ✓ Built launcher: $APP_TARGET"

if [[ "$ADD_TO_DOCK" -eq 1 ]]; then
echo "==> Step 4: Adding $INSTANCE_NAME to macOS Dock..."
INSTANCE_NAME_ENV="$INSTANCE_NAME" python3 -c "
import os, subprocess, plistlib, random, urllib.parse

name = os.environ['INSTANCE_NAME_ENV']
encoded = urllib.parse.quote(name + '.app')
target_url = f'file:///Applications/{encoded}/'

try:
    res = subprocess.run(['defaults', 'export', 'com.apple.dock', '-'], stdout=subprocess.PIPE, check=True)
    dock = plistlib.loads(res.stdout)
    apps = dock.get('persistent-apps', [])

    already = any(
        a.get('tile-data', {}).get('file-label', '').lower() == name.lower() or
        encoded in a.get('tile-data', {}).get('file-data', {}).get('_CFURLString', '')
        for a in apps
    )

    if not already:
        insert_idx = -1
        for idx, a in enumerate(apps):
            if 'antigravity' in a.get('tile-data', {}).get('file-label', '').lower():
                insert_idx = idx

        new_entry = {
            'GUID': random.randint(1000000000, 4000000000),
            'tile-type': 'file-tile',
            'tile-data': {
                'file-data': {
                    '_CFURLString': target_url,
                    '_CFURLStringType': 15
                },
                'file-label': name
            }
        }
        if insert_idx != -1:
            apps.insert(insert_idx + 1, new_entry)
        else:
            apps.append(new_entry)

        dock['persistent-apps'] = apps
        subprocess.run(['defaults', 'import', 'com.apple.dock', '-'], input=plistlib.dumps(dock), check=True)
        subprocess.run(['killall', 'Dock'], check=True)
        print(f'  ✓ Added {name} to Dock.')
    else:
        print(f'  ✓ {name} is already present in Dock.')
except Exception as e:
    print(f'  ⚠️ Notice: Could not update Dock ({e}).')
"
else
    echo "==> Step 4: Skipped Dock pinning (--no-dock)"
fi

echo "============================================================"
echo "🎉 $INSTANCE_NAME is ready!"
echo "============================================================"

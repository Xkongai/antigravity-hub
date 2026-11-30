<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="./assets/brand-logo-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="./assets/brand-logo-light.png">
  <img alt="Xkongai - AI Singularity" src="./assets/brand-logo-light.png" height="44">
</picture>

# Antigravity Hub

**Native macOS & Windows Quota Cockpit · Floating HUD · Zero-Quota Lossless Handover · N-Account Sandbox Manager for Google Antigravity**

[![Platform: macOS 14+](https://img.shields.io/badge/macOS-14.0%2B%20Native%20SwiftUI-0F172A?style=for-the-badge&logo=apple&logoColor=white)](https://github.com/Xkongai/antigravity-hub)
[![Platform: Windows 10/11](https://img.shields.io/badge/Windows-10%2F11%20Native%20WPF%20(.NET%208)-0284C7?style=for-the-badge&logo=windows&logoColor=white)](#windows-v15-native-single-file-exe)
[![Zero Telemetry](https://img.shields.io/badge/Privacy-100%25%20Local%20%26%20Zero%20Telemetry-16A34A?style=for-the-badge&logo=shield&logoColor=white)](#security--privacy)
[![License: MIT](https://img.shields.io/badge/License-MIT-6366F1?style=for-the-badge)](./LICENSE)
[![Sponsor on Afdian](https://img.shields.io/badge/Sponsor-Buy%20Me%20a%20Milk%20Tea-946CE6?style=for-the-badge)](https://afdian.com/a/XkongAi)

[简体中文](./README.md) · **English**

<br>

<img src="./assets/hero-banner.png" alt="Antigravity Hub Hero Banner" width="100%" />

</div>

---

## Highlights

- **Official Real-Time Quotas & Pacing**: Queries the official `agy` CLI (`/usage`) to display exact remaining percentages and reset countdowns for **Gemini 5-hour**, **Gemini Weekly**, **Claude/GPT 5-hour**, and **Claude/GPT Weekly**, plus live pacing insights (`Ahead of schedule`, `On track`, `Burning fast`).
- **Accurate Local Token Ledger & Shareable Monthly Compute Report Card**: Incrementally parses local `transcript.jsonl` files (< 1ms CPU) for **Today (Calendar Day)**, **This Month (Calendar Month)**, **All-Time**, **7-Day Trend Sparkline**, **Prompt Cache Hit %**, and **Model Family Mix**. One-click export renders a 2x Retina **Monthly AI Compute Report Card** PNG (saved to Desktop & copied to clipboard).
- **Zero-Quota Lossless Handover Relay (Rescue Mode)**: Even when Account A hits **0% quota** and can no longer reply, Antigravity Hub extracts recent user requests, latest progress, edited files, markdown artifacts, and `git` state directly from local disk in milliseconds—generating a ready-to-paste prompt for Account B with **zero tokens spent on Account A**.
- **Draggable Control Center & Dual-Mode Floating HUD**:
  - Standalone draggable Control Center window with **Pin on Top (📌)**, Notch clamping, and **System / Dark / Light** adaptive themes.
  - Floating **Top Banner**, **Side Panel**, or **Menu-Bar-Only** mode—with explicit **Follow Antigravity Window (auto-hide on other apps)** vs **Always on Top (fixed global HUD layer)** policy.
  - Menu bar pill (`ULTRA 95%`) and Floating HUD automatically switch accounts as you move between multiple Antigravity windows.
- **Opt-In N-Account Isolation & Smart OAuth URL Router**:
  - Create unlimited isolated Antigravity instances directly inside the UI (256-bit random Keychain secret, `chmod 600`, zero host Keychain tampering, automatic macOS Dock pinning).
  - Native **Smart OAuth URL Router** routes browser `antigravity://` callbacks back to the exact isolated window that initiated sign-in, with one-click re-activation right inside the Hub.
  - Opt-in **Cross-Sandbox Skills & MCP Sync** (automatic `.bak` backup before MCP sync; never touches credentials) + **Launch at Login** + **Low-Quota macOS Notifications (≤ 15% / 5%)** + **Privacy Email Masking**.

---

## Visual Preview

<table>
  <tr>
    <td align="center" width="50%">
      <img src="./assets/preview-control-center-dark.png" alt="Dark Control Center" width="100%" /><br/>
      <b>Dark Mode · Control Center</b>
    </td>
    <td align="center" width="50%">
      <img src="./assets/preview-control-center-light.png" alt="Light Control Center" width="100%" /><br/>
      <b>Light Mode · Control Center</b>
    </td>
  </tr>
</table>

<div align="center">
  <img src="./assets/preview-report-card.png" alt="Monthly AI Compute Report Card" width="520" />
</div>

---

## Quick Start (macOS 14.0+)

```bash
git clone https://github.com/Xkongai/antigravity-hub.git
cd antigravity-hub

# 1. Build & launch Antigravity Hub (works great for single-account users too!)
bash scripts/install-hub.sh
open -a "Antigravity Hub"

# 2. (Optional) Create an isolated secondary instance (or create via GUI inside Hub -> Extensions)
bash scripts/install-instance.sh --id pro2 --name "Antigravity Pro 2"

# 3. (Recommended for multi-account) Install Smart OAuth URL Router
bash scripts/install-router.sh
```

### Agent Skills Included
- `skills/antigravity-hub/SKILL.md` — Interactive all-in-one Skill covering Hub setup, all UI settings, zero-quota handover, and opt-in multi-account creation.
- `skills/antigravity-multi-instance/SKILL.md` — Lightweight standalone Skill for pure multi-account sandbox isolation + OAuth routing.

### Clean Uninstall
```bash
bash scripts/uninstall-hub.sh
bash scripts/uninstall-router.sh
bash scripts/uninstall-instance.sh --id pro2 --name "Antigravity Pro 2"
```

---

## Windows V1.5 (Native Single-File `.exe` + Zero-Config Auto-Bind)

Built with **C# WPF (.NET 8)** under `windows/` with full feature parity: PerMonitorV2 DPI awareness, non-activating floating HUD (`WS_EX_NOACTIVATE`), system tray integration, slide-in low-quota alerts, 2x PNG report card export, zero-quota handover, `--user-data-dir` multi-account sandboxes, and user-level (`HKCU`) Smart OAuth URL routing without Administrator privileges.

- **One-Click Auto-Bind**: Run **`Install-AntigravityHub.cmd`** (or launch `AntigravityHub.exe` once) to deploy into `%LOCALAPPDATA%\AntigravityHub\` and automatically bind your Antigravity shortcuts — **opening Antigravity launches Hub automatically, and closing all Antigravity windows exits Hub cleanly (zero idle background process)**, or switch to **Always Resident** mode inside Settings.
- **Clean Uninstall**: Uninstall directly from **Windows Settings → Apps → Antigravity Hub** or run `Uninstall-AntigravityHub.cmd` to cleanly restore original Antigravity shortcuts.

```powershell
git clone https://github.com/Xkongai/antigravity-hub.git
cd antigravity-hub

# Publish self-contained single-file binaries to windows/dist/
dotnet publish windows/AntigravityHub/AntigravityHub.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o windows/dist
dotnet publish windows/AntigravityRouter/AntigravityRouter.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o windows/dist
```

---

## Security & Privacy

- **100% Local, Zero Telemetry**: Never transmits emails, transcripts, or tokens to any external server.
- **Non-Invasive**: Never modifies `/Applications/Antigravity.app` binaries or resources; preserves Apple Code Signing and official auto-updates.
- **Per-Sandbox 256-Bit Keychain**: Dynamically generated per-machine random secrets (`chmod 600`), never mutating the host macOS default keychain.

---

## Roadmap, Sponsor & FAQ

- **Windows Support**: **Now available in V1.5!** Native C# WPF (.NET 8) single-file executables (`windows/`), automated via `.github/workflows/build-windows.yml`.
- **Support the Author**: If **Antigravity Hub** saves you time and quota every day, please consider giving a **⭐ Star** or buying the creator a milk tea on **[Afdian (`afdian.com/a/XkongAi`)](https://afdian.com/a/XkongAi)**!

<div align="center">
  <a href="https://afdian.com/a/XkongAi" target="_blank">
    <img src="./assets/afdian-sponsor-card.png" alt="Sponsor Xkongai on Afdian" width="720" />
  </a>
</div>

- **License**: MIT License. Community open-source project by **Xkongai (小孔的AI奇异点)**, not affiliated with Google.

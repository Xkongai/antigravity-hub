<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="./assets/brand-logo-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="./assets/brand-logo-light.png">
  <img alt="Xkongai - AI Singularity" src="./assets/brand-logo-light.png" height="44">
</picture>

# Antigravity Hub

**Native macOS Quota Cockpit · Floating HUD · Zero-Quota Lossless Handover · N-Account Sandbox Manager for Google Antigravity**

[![Platform: macOS 14+](https://img.shields.io/badge/macOS-14.0%2B%20Native%20SwiftUI-0F172A?style=for-the-badge&logo=apple&logoColor=white)](https://github.com/Xkongai/antigravity-hub)
[![Zero Telemetry](https://img.shields.io/badge/Privacy-100%25%20Local%20%26%20Zero%20Telemetry-16A34A?style=for-the-badge&logo=shield&logoColor=white)](#security--privacy)
[![License: MIT](https://img.shields.io/badge/License-MIT-6366F1?style=for-the-badge)](./LICENSE)
[![Sponsor on Afdian](https://img.shields.io/badge/Sponsor-Buy%20Me%20a%20Milk%20Tea-946CE6?style=for-the-badge)](https://afdian.com/a/XkongAi)
[![Windows Roadmap](https://img.shields.io/badge/Windows-V1.5%20Roadmap-0284C7?style=for-the-badge&logo=windows&logoColor=white)](#roadmap--faq)

[简体中文](./README.md) · **English**

<br>

<img src="./assets/hero-banner.png" alt="Antigravity Hub Hero Banner" width="100%" />

</div>

---

## Highlights

- **Zero-Activation Official Quotas, Burn-Rate ETA & 7-Day Standard Line**: Uses official non-interactive `agy --print "/usage" --output-format json` (0 tokens spent, zero Terminal onboarding wizard) to sync exact remaining quotas and UTC reset countdowns for **Gemini 5h/Weekly** and **Claude/GPT 5h/Weekly** (also viewable in the 2×2 top-banner dropdown). Weekly bars feature a **7-day equal-division grid**, a live **remaining-time standard-line pin**, Claude/CodexBar-style **projected time-to-exhaustion (ETA + clock)**, actual daily burn rate, and **dynamic safe daily allowance** so you never burn out before reset.
- **Accurate Local Token Ledger & Shareable Monthly Compute Report Card**: Incrementally parses local `transcript.jsonl` files (< 1ms CPU) for **Today (Calendar Day)**, **This Month (Calendar Month)**, **All-Time**, **7-Day Trend Sparkline**, **Prompt Cache Hit %**, and **Model Family Mix**. One-click export renders a 2x Retina **Monthly AI Compute Report Card** PNG (saved to Desktop & copied to clipboard).
- **Zero-Quota Lossless Handover Relay (Rescue Mode)**: Even when Account A hits **0% quota** and can no longer reply, Antigravity Hub extracts recent user requests, latest progress, edited files, markdown artifacts, and `git` state directly from local disk in milliseconds—generating a ready-to-paste prompt for Account B with **zero tokens spent on Account A**.
- **Draggable Control Center & Dual-Mode Floating HUD**:
  - Standalone draggable Control Center window with **Pin on Top (📌)**, Notch clamping, and **System / Dark / Light** adaptive themes.
  - Floating **Top Banner**, **Side Panel**, or **Menu-Bar-Only** mode—with explicit **Follow Antigravity Window (auto-hide on other apps)** vs **Always on Top (fixed global HUD layer)** policy.
  - Menu bar pill (`ULTRA 95%`) and Floating HUD automatically switch accounts as you move between multiple Antigravity windows.
- **Opt-In N-Account Isolation & Smart OAuth URL Router**:
  - Create unlimited isolated Antigravity instances directly inside the UI (256-bit random Keychain secret, `chmod 600`, zero host Keychain tampering, automatic macOS Dock pinning).
  - Native **Smart OAuth URL Router** routes browser `antigravity://` callbacks back to the exact isolated window that initiated sign-in, with one-click re-activation right inside the Hub.
  - Opt-in **Cross-Sandbox Skills & MCP Sync** (automatic `.bak` backup before MCP sync; never touches credentials) + **Launch at Login** + **Slide-In Low-Quota HUD Alerts (≤ 15% / 5%, persisted per reset cycle — zero spam)** + **Live System / Dark / Light Theme Sync** + **Privacy Email Masking**.

---

## Visual Preview

<table>
  <tr>
    <td align="center" width="50%">
      <img src="./assets/preview-control-center-dark.png" alt="Dark Control Center" width="100%" /><br/>
      <b>Dark Mode · Control Center (Weekly ETA + 7-Day Standard Line)</b>
    </td>
    <td align="center" width="50%">
      <img src="./assets/preview-control-center-light.png" alt="Light Control Center" width="100%" /><br/>
      <b>Light Mode · Control Center (Live Follow-System Theme)</b>
    </td>
  </tr>
</table>

<div align="center">
  <img src="./assets/preview-top-banner-light.png" alt="Floating Top Banner (Gemini & Claude 5h/Weekly)" width="78%" /><br/>
  <sub><b>Floating Top Banner</b> — Symmetrical <code>Gemini 5h / Weekly</code> + <code>Claude 5h / Weekly</code> with activity-driven fast sync</sub><br/><br/>
  <img src="./assets/preview-top-banner-expanded-dark.png" alt="Expanded 2x2 Official Reset Countdowns" width="78%" /><br/>
  <sub><b>Expanded 2×2 Dropdown</b> — All 4 official quotas and exact reset countdowns at a glance</sub><br/><br/>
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

## Security & Privacy

- **100% Local, Zero Telemetry**: Never transmits emails, transcripts, or tokens to any external server.
- **Non-Invasive**: Never modifies `/Applications/Antigravity.app` binaries or resources; preserves Apple Code Signing and official auto-updates.
- **Per-Sandbox 256-Bit Keychain**: Dynamically generated per-machine random secrets (`chmod 600`), never mutating the host macOS default keychain.

---

## Roadmap, Sponsor & FAQ

- **Windows Support**: Planned for **V1.5** (cross-platform floating HUD + isolated user-data-dir launchers + official `agy` CLI sync).
- **Support the Author**: If **Antigravity Hub** saves you time and quota every day, please consider giving a **⭐ Star** or buying the creator a milk tea on **[Afdian (`afdian.com/a/XkongAi`)](https://afdian.com/a/XkongAi)**!

<div align="center">
  <a href="https://afdian.com/a/XkongAi" target="_blank">
    <img src="./assets/afdian-sponsor-card.png" alt="Sponsor Xkongai on Afdian" width="720" />
  </a>
</div>

- **License**: MIT License. Community open-source project by **Xkongai (小孔的AI奇异点)**, not affiliated with Google.

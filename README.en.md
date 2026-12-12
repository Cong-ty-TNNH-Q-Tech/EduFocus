<div align="center">

# 🎓 EduFocus

**Responsible study monitoring — protecting your child's focus on the computer.**

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](./LICENSE)
[![CI](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/actions/workflows/ci.yml/badge.svg)](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/actions/workflows/ci.yml)
[![Status](https://img.shields.io/badge/status-in%20development-blue)]()
[![Platform](https://img.shields.io/badge/platform-Windows%2011-0078D6)]()
[![PRs Welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg)](./CONTRIBUTING.md)

🇬🇧 **English** | **[Tiếng Việt](./README.md)**

</div>

---

## 🎯 The Problem

Students open their computers for online classes but easily get pulled into AI chatbots, social media, games, or entertainment videos. Parents lack a simple tool to:

- Keep the study environment focused without configuring a router or firewall.
- Know how long their child studied and whether they stayed focused.
- Turn protection on/off with a password, without the child removing it.

**EduFocus** is built for exactly that.

---

## ✨ Key Features

> This is the **planned MVP** scope, not a released build. Known limitations are listed below.

| Feature | Description |
|---|---|
| 🔐 **Parent PIN** | Only parents can enable/disable protection, edit the blocklist, view reports, or exit the app |
| 🚫 **Chatbot blocking** | Blocks target chatbot domains (ChatGPT, Claude, Gemini, Copilot, Perplexity, Character.AI, DeepSeek…) and configured apps |
| 📋 **Flexible blocklist** | Add custom domains/apps, temporary allowlists for permitted homework |
| 🕒 **Protection schedule** | Automatically enable/disable protection by weekly study hours |
| 📊 **Study session tracking** | Records study time, active apps/domains (best-effort), and observed blocked attempts |
| 👁️ **Iris Gaze & Yawn estimate (RAM)** | 2-stage local ONNX pipeline (`YuNet` + 478-point `FaceMesh/Iris`) in RAM detects off-screen gaze, EAR/PERCLOS eye fatigue, and yawning (MAR) with 3-second calibration and note-taking tolerance |
| 🖥️ **Online class detection** | Separate tracking for Google Meet, Microsoft Teams, and Zoom (gracefully yields webcam to active online classes) |
| 🔒 **Local-first** | Cloud is off by default and local web/AI blocking + schedules are free forever; optional Cloud Relay syncs aggregate reports, remote protection toggles, opt-in Zero-Knowledge E2EE live snapshots (`X25519 + AES-256-GCM` Burn-on-Read with mandatory student transparency banner), and B2C Family / B2B School (`EDU-SCH-...`) `Ed25519` offline leases |
| 🛡️ **Basic tamper resistance** | Tray hiding, PIN-protected exit; a background Windows Service keeps protection active while the UI is closed and auto-restarts after crash/reboot (~60s via SCM) |
| 📈 **Parent reports** | Daily/weekly dashboard, timeline, distractions, blocked attempts, CSV export |

---

## 🔒 Privacy First

EduFocus is designed **not to be spyware**:

- **No photos, videos, or audio are stored.** Webcam frames are processed in memory only to derive a state.
- **No page content, messages, or clipboard are captured.**
- **No study data is sent to the cloud by default.** Everything lives in a local **SQLCipher-encrypted**
  SQLite database. Only when a parent explicitly pairs a phone (Phase 8) can eight aggregate event
  types leave the device over HTTPS (plus short-lived 5-minute remote protection toggle commands, with local Android biometric/screen-lock authentication required to disable protection and zero PIN transmission); app/website names are shared by default after pairing and parents
  can turn **session activity sharing** off at any time. No full URLs, window titles, page content, raw samples, PINs or
  camera data are uploaded. Blocked-website alerts include only the local date, never the site or
  window. Push notifications are delivered directly from the Cloud Relay over a built-in **WebSocket (`WSS /v1/push/stream`)** connection (no Google Play Services and no third-party app required by default), with RFC8291-encrypted **Web Push / UnifiedPush (e.g., ntfy)** available as an optional fallback. If update checks are enabled, only the app version (`User-Agent: EduFocus/{version}`, without OS details) is sent to GitHub Releases and GitHub can still see the device IP.
- **Data is encrypted at rest:** DB, WAL and backups use SQLCipher; the 32-byte key is protected with
  DPAPI `LocalMachine` in `%ProgramData%\EduFocus\edufocus.key`, bound to the device and never logged.
  The key is not the PIN; if you back up the DB yourself, back up `edufocus.key` too and restore only
  on the same machine.
- **No identity recognition**, no face embeddings, no emotion analysis.
- Reports always show **camera coverage** and **confidence** so parents don't misread results.
- The app should be disclosed openly to the student; covert monitoring is discouraged.

**Transparency records:**

- [Privacy Notice](./docs/privacy-notice.md) — data, purposes, storage, retention, parent/student
  rights and contact channel. It is shown in the installer and can be reopened from onboarding or
  Parent Mode before monitoring is enabled (Vietnamese).
- [DPIA](./docs/dpia.md) — data map, risk assessment, data-request process (acknowledged within
  72 business hours, completed within 30 days) and incident response (Vietnamese).
- [Third-party notices](./THIRD-PARTY-NOTICES.md) — license inventory for every library shipped in
  the MSI/ZIP.
- [Phase 9 Architecture & Capability Spec](./docs/phase9-capability-and-roadmap.md) and
  [Phase 9 E2E Checklist](./docs/phase9-e2e-checklist.md) — Iris Gaze/Yawn AI, Zero-Knowledge E2EE
  Live Snapshots, and B2C/B2B School Licensing (Vietnamese).

**Deleting data:** Parent Mode → "Dữ liệu & quyền riêng tư" → delete all observation data with the
PIN; the uninstaller can also remove `%ProgramData%\EduFocus` (DB, backups and `edufocus.key`).
Details and response deadlines are
in [privacy notice §10](./docs/privacy-notice.md#10-yêu-cầu-xóa-dữ-liệu-và-thời-hạn-phản-hồi)
(Vietnamese).

> **Limitation:** A webcam is not an infrared eye tracker. "Focus" is an estimate, not absolute proof. When Google Meet/Teams is using the camera, the app may not be able to observe if the machine does not support Multi-App Camera.
>
> **Blocking:** Hosts blocks domains but does not log HTTPS. The block page appears over both HTTP and HTTPS: EduFocus uses a local root CA (trusted only while protection is ON) to sign a temporary certificate for each blocked domain. Chrome/Edge show the block page normally; Firefox still warns about the certificate. Blocked-attempt counts are therefore **best-effort**, not absolute totals.

---

## 🧭 How It Works

```text
Parent creates a PIN
        ↓
Protection ON (manual or scheduled)
        ↓
Blocks chatbot domains + disallowed apps
        ↓
Records study sessions, apps/domains (best-effort), and attention states
        ↓
Parent reviews reports; student sees a block page over both HTTP and HTTPS
        ↓
Protection turns off with PIN, remotely from the paired parent phone, or when the schedule window ends
```

### Two modes

| Mode | For | Permissions |
|---|---|---|
| **Parent Mode** | Parents | Full configuration, reports, protection control |
| **Student Mode** | Students | View status, study time, block page; no configuration changes |

---

## 🖥️ Platform

- ✅ **Windows 11 23H2+** (64-bit) — primary platform
- ⚠️ Windows 10 22H2: may run, but Windows 10 is out of official support
- 🔜 macOS — not supported
- 🌐 Chrome/Edge/Firefox for domain blocking via hosts; block page over HTTP and HTTPS (Firefox warns about the certificate)
- 🎥 Built-in or external webcam (optional, for attention)
- 📱 Android 8.0+ (API 26) for the optional **EduFocus Parent** app (Phase 8); push uses built-in native WebSocket (`WSS /v1/push/stream`) with no Google Play Services or third-party app required (UnifiedPush/ntfy supported as an optional fallback)

---

## 🏗️ Tech Stack

| Layer | Technology |
|---|---|
| **UI** | WPF .NET 10 LTS, CommunityToolkit.Mvvm (new UI in Phase 6) |
| **Architecture** | Clean Architecture + Ports & Adapters |
| **Database** | SQLite (SQLCipher) + EF Core 10 |
| **Blocking** | Windows hosts file (exact domains) + local HTTP/HTTPS block page (local CA) |
| **Activity** | Win32 foreground window, WMI, UI Automation |
| **Attention** | OpenCvSharp4 + ONNX Runtime (MediaPipe Face/Iris) |
| **Background protection** | Windows Service `EduFocusProtection` (LocalSystem) + named-pipe IPC with ACL and process-image verification |
| **Security** | PBKDF2-SHA256; no other secrets stored |
| **Installer** | WiX Toolset v4 (MSI, installs the Windows Service) |
| **Cloud relay (Phase 8)** | ASP.NET Core .NET 10 Web API + SQLite, Docker; native WSS push (`/v1/push/stream`) + optional Web Push/UnifiedPush fallback |
| **Mobile (Phase 8)** | .NET MAUI `net10.0-android` (`com.qtech.edufocus.parent`) |
| **CI/CD** | GitHub Actions |

---

## 🚀 Install & Run

### Release

> EduFocus is being migrated from the predecessor project **Don't Be Lazy**. The MVP release is planned after Phase 7; features described here are not released yet.

Once released, download from [Releases](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/releases). Each release ships an MSI, a portable ZIP, an install guide and `SHA256SUMS.txt`; verify SHA-256 (and the code signature when present) before installing. Requirements: Windows 10 22H2/Windows 11 x64; the release UI (`EduFocus.exe`) requires **Administrator** (`requireAdministrator` manifest, triggering UAC so the UI can access the `Administrators`/`SYSTEM` ACL-protected SQLCipher database in `%ProgramData%\EduFocus`). See [docs/installer.md](./docs/installer.md) and [docs/release-process.md](./docs/release-process.md) for details. For the Android parent app, see [mobile/README.md](./mobile/README.md) (signed APK, version rules and install steps).

### Run from source

**Current requirements:** .NET 10 SDK, Windows 11 23H2+ 64-bit (Windows 10 22H2 best-effort).

```bash
git clone https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus.git
cd EduFocus

dotnet restore EduFocus.slnx
dotnet run --project src/EduFocus.WPF/EduFocus.WPF.csproj
```

Run tests:

```bash
dotnet test EduFocus.slnx --configuration Release
```

> The entire solution targets .NET 10 LTS and EF Core 10; Windows 11 23H2+ is the primary platform, Windows 10 22H2 is best-effort.
>
> The 1.x codebase has been removed (issue #7). The app currently starts into a minimal
> foundation shell; MVP features will land phase by phase. See [legacy-cleanup.md](./docs/legacy-cleanup.md).

---

## 📚 Documentation

- [📄 BA Document](./docs/ba_document.md) — Requirements, features, rules, NFRs (Vietnamese)
- [📋 Use Cases](./docs/use_cases.md) — Detailed flows UC01–UC20 (Vietnamese)
- [🏛️ System Architecture](./docs/system_architecture.md) — Architecture and design decisions (Vietnamese)
- [☁️ Cloud Backend (Phase 8)](./docs/cloud-backend.md) — API, cloud schema, retention and operations (Vietnamese)
- [📱 Cloud relay ADR](./docs/adr/ADR-20-optional-cloud-relay.md) — optional cloud relay decision (Vietnamese)
- [📱 Activity sharing ADR](./docs/adr/ADR-21-session-activity-sharing.md) — per-session activity sharing (on by default after pairing; can be turned off)
- [📱 Remote control ADR](./docs/adr/ADR-22-remote-protection-control.md) — remote protection enable/disable from the parent app (Vietnamese)
- [📱 Mobile app & APK install](./mobile/README.md) — four screens, remote protection toggle, push, signing and Android install guide (Vietnamese)
- [🧪 Phase 8 E2E checklist](./docs/phase8-e2e-checklist.md) — test matrix, privacy checks and demo script (Vietnamese)
- [🗄️ Database Schema](./docs/database_schema.md) — SQLite schema, indexes, retention (Vietnamese)
- [🧩 Domain Invariants](./docs/domain-invariants.md) — Entity invariants and domain/DB/use-case boundaries (Vietnamese)
- [📝 Changelog](./CHANGELOG.md)
- [🤝 Contributing](./CONTRIBUTING.md)
- [🔒 Security](./SECURITY.md)
- [🔏 Privacy Notice](./docs/privacy-notice.md) — current privacy notice (Vietnamese)
- [📊 DPIA](./docs/dpia.md) — data protection impact assessment (Vietnamese)
- [⚖️ Third-Party Notices](./THIRD-PARTY-NOTICES.md) — third-party license inventory

---

## 🗺️ Roadmap

- [x] Re-define product and scope
- [x] Rewrite BA, Use Cases, Architecture, Database Schema
- [ ] Phase 0: Camera + blocking + tamper-resistance spikes
- [ ] Phase 1: Clean up legacy code, rename to EduFocus, new schema
- [ ] Phase 2: PIN, Parent Mode, protection toggle
- [ ] Phase 3: Chatbot blocking engine + block page
- [ ] Phase 4: Study sessions + activity tracking
- [ ] Phase 5: Attention monitoring
- [ ] Phase 6: Dashboard, reports, settings
- [ ] Phase 7: Hardening, installer, CI, MVP release
- [x] Phase 8: Optional cloud relay + Android parent app + push notifications (implemented; real-device E2E remains the release gate, see the [checklist](./docs/phase8-e2e-checklist.md))

---

## 🔍 Logs & troubleshooting

- UI technical logs: `%LOCALAPPDATA%\EduFocus\logs\edufocus-YYYYMMDD.log`; service logs:
  `%PROGRAMDATA%\EduFocus\logs\edufocus-YYYYMMDD.log` — at most 10 MB per file, kept for 14 days.
- Every line has a UTC timestamp, level, category and correlation id; PINs, recovery codes, tokens and full URLs are redacted before writing.
- Service status: `EduFocus.Service.exe --health` (requires admin); run `--console` to stream the
  service log while troubleshooting.
- When reporting a bug, attach the log files around the failure plus the EduFocus version, Windows version and reproduction steps. Never attach the database or webcam images/video.

---

## ⚠️ Known Limitations

- The PIN is not a security boundary if the student shares the Windows account or has Administrator rights. The data-folder ACL only separates access when parent and student use separate Windows accounts; the PIN protects the UI, not the database file.
- The hosts file can be bypassed via DoH/DoT, VPN, or a proxy. Chrome/Edge Secure DNS is disabled while
  protection is ON (restored when OFF/uninstalled); the browser must be restarted. Firefox DoH/DoT, VPN and proxies can still bypass it.
- Hosts does not log HTTPS access; blocked-attempt counts are best-effort only.
- The HTTPS block page relies on a local root CA: Chrome/Edge display it normally, Firefox still warns. The root is trusted only while protection is ON and removed on OFF/uninstall.
- App blocking may close/kill a process and lose unsaved data; EduFocus sends `WM_CLOSE` before killing.
- Detailed reports are limited to 30 days; long-range data uses session summaries (365 days).
- Webcam-based attention is an estimate and must not be treated as certain.
- Google Meet/Teams may hold the camera on machines without Multi-App Camera support.
- New or embedded chatbots cannot all be detected.
- The process watcher relies on process name/path; renamed or portable apps may evade detection.
- The app cannot resist a user with SYSTEM/admin privileges; Windows shutdown/logoff remains a bypass.
- Installed builds run a Windows Service: it runs as LocalSystem, keeps protection active while the UI is closed and is restarted by the SCM after a crash (~60 seconds; up to 3 times per day). An admin/SYSTEM user can still stop/disable/remove the service. The UI still requires admin in this build because it reads/writes the ACL-protected database. Portable/source builds use the resident watchdog instead: the app is restarted within ≤ 30 seconds, and a killed watchdog is restored by a scheduled task within about 60 seconds. Uninstall PIN is best-effort.
- Cloud push uses a direct **WebSocket (`WSS /v1/push/stream`)** foreground service to the Cloud Relay by default (no Google Play Services or third-party distributor required; UnifiedPush/ntfy Web Push is an optional fallback); delivery latency still depends on network connectivity and OEM Android battery policies. The mobile app shows 7/31-day aggregate data, protection state, remote protection enable/disable (5-minute TTL, biometric/device lock required to disable) and — when session activity sharing is on (default after pairing) — app/website names per session (no URLs/titles, 30-day retention); it cannot edit the blocklist or view the screen remotely.
- Uninstalling the mobile app does not delete cloud data; use "Xóa dữ liệu trên cloud" in the app first.

EduFocus aims to **support study habits**, not to enable covert surveillance or exam cheating.

---

## 🤝 Contributing

Contributions are welcome. Please read [CONTRIBUTING.md](./CONTRIBUTING.md) before opening a Pull Request.

---

## 📜 License

Distributed under the [MIT License](./LICENSE). The licenses of bundled third-party libraries are
listed in [THIRD-PARTY-NOTICES.md](./THIRD-PARTY-NOTICES.md).

© 2026 ThanhTrunggDEV. EduFocus is built on the MIT-licensed Don't Be Lazy project.

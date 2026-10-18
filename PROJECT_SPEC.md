# GameServer Blocker - Product & Technical Specification

## 1. Product Overview
GameServer Blocker is a modern Windows desktop utility that gives players seamless control over match-server regions for online multiplayer games.
- Supported Games:
  - Overwatch 2 (Google Cloud regional server infrastructure)
  - Deadlock (Valve Steam Datagram Relay / SDR server network)
  - Dead by Daylight (Amazon Web Services / AWS dedicated server infrastructure)
- Target Audience: Gamers seeking optimal ping and match quality without needing network engineering or firewall expertise.
- Author & Publisher: Talal
- Target OS: Windows 10 (64-bit) and Windows 11 (64-bit)
- Framework: .NET 10 LTS (self-contained, standalone deployment)
- Architecture: Unelevated WPF MVVM client (asInvoker) + on-demand elevated worker process
- Repository: https://github.com/TALALxA/GameServerBlocker

## 2. Core Operational Invariants
1. Server Selection Only: The application influences match-server routing only. It NEVER blocks game account authentication, login, friends list, matchmaking queues, Steam infrastructure, or Battle.net services.
2. Targeted Rules: Firewall rules target specific game executables (Overwatch.exe, project8.exe, DeadByDaylight.exe) and never apply system-wide network blocks.
3. Transactional Safety: Firewall rules use generation-tagged atomic replacement (create disabled -> verify -> enable -> remove old generation).
4. Zero Developer Jargon in UI: All user-facing views present intuitive plain-English options (e.g., "Allow All Servers", "Block Middle East", "Europe Only"). Technical concepts (CIDR, IPv4/IPv6 subnets, generation IDs, sync tokens) are handled entirely behind the scenes.
5. Pure ASCII Encoding: All project files (.cs, .xaml, .json, .md) are 100% ASCII-compliant.

## 3. Supported Games & Data Feeds
### Overwatch 2
- Executable: Overwatch.exe
- Detection: Extended detection chain:
  1. Saved custom executable path in settings
  2. Currently running Overwatch process
  3. Windows Uninstall Registry (Battle.net)
  4. Steam libraryfolders.vdf parser (Steam AppId 2357570)
  5. Default common install directories
  6. User manual file browse
- Server Data Feed: Google Cloud publicly published IP ranges (https://www.gstatic.com/ipranges/cloud.json) retrieved dynamically via HTTPS.
- Profiles:
  - Allow All Servers (no blocking)
  - Block Middle East (me-* regional scopes)
  - Block Asia (asia-* regional scopes, excluding Australia)
  - Block Outside Europe (all regional scopes outside europe-* and global)

### Deadlock
- Executable: project8.exe / deadlock.exe
- Detection: Extended detection chain:
  1. Saved custom executable path in settings
  2. Currently running process
  3. Steam libraryfolders.vdf parser (Steam AppId 1422450)
  4. Default common install directories
  5. User manual file browse
- Server Data Feed: Valve Steam Datagram Relay (SDR) network configuration retrieved dynamically.
- Profiles:
  - Allow All Servers (no blocking)
  - Block Middle East (Dubai / dxb SDR relays)
  - Block Asia (Asian SDR clusters)
  - Block Outside Europe (Non-European SDR clusters)

### Dead by Daylight
- Executable: DeadByDaylight.exe
- Detection: Extended detection chain:
  1. Saved custom executable path in settings
  2. Currently running process
  3. Steam libraryfolders.vdf parser (Steam AppId 381210)
  4. Epic Games installation manifests
  5. Default common install directories
  6. User manual file browse
- Server Data Feed: Amazon Web Services (AWS) public IP ranges retrieved dynamically via HTTPS.
- Profiles:
  - Allow All Servers (no blocking)
  - Block Middle East (me-* regional scopes)
  - Block Asia (ap-* regional scopes)
  - Block Outside Europe (all non-eu AWS clusters)

## 4. Application Architecture
### Solution Structure
- GameServerBlocker.sln
  - src/GameServerBlocker.Core: Pure business logic, models, IP network parsing, and interfaces (zero WPF dependencies).
  - src/GameServerBlocker.Infrastructure: Windows Firewall COM adapter (INetFwPolicy2), HTTP data services, game locators, settings storage, file logging, and Windows startup registry service.
  - src/GameServerBlocker.Elevated: On-demand elevated IPC worker executable running with requireAdministrator to execute firewall modifications without restarting the main app.
  - src/GameServerBlocker.App: Modern WPF MVVM client using CommunityToolkit.Mvvm, custom dark title bar, system tray manager, and settings views.
  - tests/GameServerBlocker.Core.Tests: Comprehensive xUnit test suite (315 unit tests, 100% passing).

### Windows Firewall COM & Elevated IPC
- COM Interop: Directly interfaces with INetFwPolicy2 and INetFwRule for high-performance rule management (< 30 ms per operation).
- Rule Splitting: Automatically chunks large subnet lists into individual rules of <= 500 prefixes to ensure full Windows Firewall COM stability.
- Dual-Stack Support: Manages both IPv4 and IPv6 subnets in distinct rules.
- On-Demand Elevation: The client UI runs unelevated (standard user). When applying firewall changes, it communicates with GameServerBlocker.Elevated via a secure named pipe IPC channel with mutual authentication.

## 5. Single-Instance Enforcement
- Guard: Session-scoped mutex "Local\GameServerBlocker_SingleInstance_Mutex_9D423F8B".
- Multi-Launch Behavior:
  - If a user opens a secondary instance while the application is already running, the new process broadcasts "GameServerBlocker_RestoreWindow_Message".
  - The existing instance receives the message in its WndProc hook, unhides/restores the window, brings it to the foreground, and activates it.
  - The secondary instance terminates immediately without spawning duplicate windows or tray icons.

## 6. System Tray & Windows Startup
- Native System Tray: Built with Win32 Shell_NotifyIconW and ExtractIconW using the application's high-resolution embedded icon (zero WinForms dependencies).
- Dark Context Menu: Allows profile switching, status inspection, settings opening, and clean application shutdown.
- Minimize to Tray on Close: When enabled, closing the main window hides it into the notification tray, keeping firewall rules continuously enforced in the background.
- Windows Startup: Configured via HKCU\Software\Microsoft\Windows\CurrentVersion\Run under "GameServerBlocker".
  - Launches with --minimized flag to boot silently into the system tray.
  - Requires standard user privileges (no UAC prompt on boot).
  - Controlled only by the in-app Settings toggle; the installer does not create the entry. The uninstaller cleans it from every loaded user hive.

## 7. User Interface & Presentation
- Custom Title Bar: Standard OS title bars are disabled across all windows. Custom 36px dark title bar (#141722) with immersive dark mode chrome, caption buttons (Minimize, Maximize/Restore, Close), and draggable caption area.
- Main Window:
  - Left navigation rail with official game emblems (Overwatch 2, Deadlock, Dead by Daylight).
  - Selected game header with active status badge.
  - Server Regions table with checkbox selection, region name, location tags, and Allowed/BLOCKED status badges.
  - Matchmaking guidance tip sub-text in tip accent blue.
  - Game executable path card with automatic detection status and "Browse..." button.
  - Primary "Apply Settings" button with busy indicator and error feedback.
- Settings View:
  - Unified toggle button in custom title bar utility area ([Settings] / [Back]) providing instant navigation.
  - Card-based sections:
    - Startup: Start with Windows and start minimized checkboxes.
    - System Tray: Minimize to tray on close with clear explanation.
    - Application Logs: Log folder path on disk with "Open Logs" and "Copy" buttons.

## 8. Logging & Diagnostics
- Log Location: %LOCALAPPDATA%\GameServerBlocker\Logs\
- Retention Policy: Rolling file logging with automatic cleanup after 3 days or 5 MB maximum size.
- Clean Operational Logging: Pure transient view events (such as game tab switching) are suppressed from log output to keep troubleshooting logs clean and actionable.

## 9. Current Status
- Version: v1.0.1
- Build: Release
- Test Suite: 332 / 332 unit tests passing (0 failures, 0 warnings)
- Encoding: 100% pure ASCII verified
- Installer: Inno Setup 6 standalone executable package with custom uninstall options and clean firewall restoration
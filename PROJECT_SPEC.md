# GameServer Blocker - Product & Technical Specification

## 1. Product Overview
GameServer Blocker is a modern Windows desktop utility that gives players seamless control over match-server regions for online multiplayer games.
- Supported Games:
  - Overwatch 2 (Google Cloud regional server infrastructure)
  - Deadlock (Valve Steam Datagram Relay / SDR server network)
- Target Audience: Gamers seeking optimal ping and match quality without needing network engineering or firewall expertise.
- Author & Publisher: TALAL
- Target OS: Windows 10 (64-bit) and Windows 11 (64-bit)
- Framework: .NET 10 LTS (self-contained, standalone deployment)
- Architecture: Unelevated WPF MVVM client (asInvoker) + on-demand elevated worker process

## 2. Core Operational Invariants
1. Server Selection Only: The application influences match-server routing only. It NEVER blocks game account authentication, login, friends list, matchmaking queues, Steam infrastructure, or Battle.net services.
2. Targeted Rules: Firewall rules target specific game executables (Overwatch.exe, project8.exe) and never apply system-wide network blocks.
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
- Executable: project8.exe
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

## 4. Application Architecture
### Solution Structure
- GameServerBlocker.sln
  - src/GameServerBlocker.Core: Pure business logic, models, IP network parsing, and interfaces (zero WPF dependencies).
  - src/GameServerBlocker.Infrastructure: Windows Firewall COM adapter (INetFwPolicy2), HTTP data services, game locators, settings storage, file logging, and Windows startup registry service.
  - src/GameServerBlocker.Elevated: On-demand elevated IPC worker executable running with requireAdministrator to execute firewall modifications without restarting the main app.
  - src/GameServerBlocker.App: Modern WPF MVVM client using CommunityToolkit.Mvvm, custom dark title bar, system tray manager, and settings views.
  - tests/GameServerBlocker.Core.Tests: Comprehensive xUnit test suite (172 unit tests, 100% passing).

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
  - Left navigation rail with official game emblems (Overwatch 2, Deadlock).
  - Selected game header with active status badge.
  - 4 mutually exclusive profile cards (Allow All, Block Middle East, Block Asia, Block Outside Europe).
  - Game executable path card with automatic detection status and "Change..." browse button.
  - Primary "Apply Settings" button with busy indicator and error feedback.
- Settings Window:
  - Minimal 2-tab hub:
    - General: Startup with Windows toggles, Minimize to tray on close toggle, and Application Logs (with disk path displayed and "Open Logs" button).
    - Status: Server blocker current filter and game server list status.
  - Jargon-free: No complex technical metrics (CIDR, subnet numbers, sync tokens, etc.).

## 8. Logging & Diagnostics
- Log Location: %LOCALAPPDATA%\GameServerBlocker\Logs\
- Retention Policy: Rolling file logging with 1 MB per file and a maximum of 10 archived log files (10 MB absolute maximum disk usage).
- Startup Reconciliation: Automatically checks on boot whether active firewall rules match settings, restoring or cleaning rules as needed.

## 9. Current Status & Next Milestones
- Completed:
  - Stage 0: Live Overwatch gameplay validation & COM suite feasibility (PASSED)
  - Core & Infrastructure data pipelines for Overwatch and Deadlock
  - Windows Firewall COM adapter and elevated IPC helper
  - Modern WPF MVVM user interface with official extracted game emblems
  - System Tray integration with dark context menu
  - "Start with Windows" feature with --minimized background launch
  - Single-Instance enforcement with window restore broadcast
  - Minimal, generic Settings hub with direct log directory path display
  - 172 / 172 unit tests passing (0 failures, 0 warnings)
  - 100% pure ASCII compliance verified
- Remaining Release Milestone:
  - Windows Installer & Clean Uninstaller (Inno Setup / WiX)
    - Full firewall rule cleanup upon uninstallation
    - Desktop & Start Menu shortcuts
    - Release packaging and publisher branding (TALAL)
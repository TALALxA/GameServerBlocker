# GameServer Blocker - Product & Technical Specification

## 1. Product Overview
GameServer Blocker is a modern Windows desktop utility that gives players seamless control over match-server regions for online multiplayer games.
- Supported Games:
  - Overwatch 2 (Google Cloud regional server infrastructure)
  - Deadlock (Valve Steam Datagram Relay / SDR server network)
  - Dead by Daylight (Amazon Web Services / AWS dedicated server infrastructure)
  - Counter-Strike 2 (Valve Steam Datagram Relay / SDR server network)
- Target Audience: Gamers seeking optimal ping and match quality without needing network engineering or firewall expertise.
- Author & Publisher: Talal
- Target OS: Windows 10 (64-bit) and Windows 11 (64-bit), .NET 10 LTS
- Architecture: Unelevated WPF MVVM client (asInvoker) + on-demand elevated worker process
- Repository: https://github.com/TALALxA/GameServerBlocker

## 2. Core Operational Invariants
1. Server Selection Only: The application influences match-server routing only. It NEVER blocks game account authentication, login, friends list, matchmaking queues, Steam infrastructure, or Battle.net services.
2. Targeted Rules: Firewall rules target specific game executables (Overwatch.exe, project8.exe / deadlock.exe, DeadByDaylight-Win64-Shipping.exe / DeadByDaylight-EGS-Shipping.exe / DeadByDaylight.exe, cs2.exe) and never apply system-wide network blocks.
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
  - Individual and multi-region blocks across all 6 regions: Middle East (me-*), Asia (asia-* excluding Australia), Europe (europe-*), North America (us-*, northamerica-*), South America (southamerica-*), and Oceania (australia-*)
  - Legacy region-only profiles: Europe Only, Middle East Only, Asia Only

### Deadlock
- Executable: project8.exe / deadlock.exe
- Detection: Extended detection chain:
  1. Saved custom executable path in settings
  2. Currently running process
  3. Steam libraryfolders.vdf parser (Steam AppId 1422450)
  4. Default common install directories
  5. User manual file browse
- Server Data Feed: Valve Steam Datagram Relay (SDR) network configuration (https://api.steampowered.com/ISteamApps/GetSDRConfig/v1?appid=1422450) retrieved dynamically via HTTPS (with offline backup relays if unreachable).
- Profiles:
  - Allow All Servers (no blocking)
  - Individual and multi-region blocks across all 6 SDR clusters: Middle East, Asia, Europe, North America, South America, and Oceania
  - Legacy region-only profiles: Europe Only, Middle East Only, Asia Only

### Dead by Daylight
- Executable: DeadByDaylight-Win64-Shipping.exe (Steam) / DeadByDaylight-EGS-Shipping.exe (Epic Games) / DeadByDaylight.exe (fallback launcher)
- Detection: Extended detection chain:
  1. Saved custom executable path in settings
  2. Currently running process
  3. Steam libraryfolders.vdf parser (Steam AppId 381210)
  4. Epic Games dynamic scanner (manifests, LauncherInstalled.dat, Epic config, and moved folders across fixed drives)
  5. Default common install directories
  6. User manual file browse
- Server Data Feed: Amazon Web Services (AWS) public EC2 IP ranges (https://ip-ranges.amazonaws.com/ip-ranges.json) retrieved dynamically via HTTPS (with offline backup ranges if unreachable).
- Profiles:
  - Allow All Servers (no blocking)
  - Individual and multi-region blocks across 5 available AWS clusters: Asia (ap-*, cn-* excluding Oceania), Europe (eu-*, eusc-*), North America (us-*, ca-*, mx-*), South America (sa-*), and Oceania (ap-southeast-2, ap-southeast-4)
  - Middle East is unavailable (shown as N/A in the UI; MiddleEast and OutsideMiddleEast are excluded because Dead by Daylight has no Middle East AWS regions)
  - Legacy region-only profiles: Europe Only, Asia Only

### Counter-Strike 2
- Executable: cs2.exe
- Detection: Extended detection chain:
  1. Saved custom executable path in settings
  2. Currently running cs2 process
  3. Steam libraryfolders.vdf parser across all configured drives (Steam AppId 730)
  4. Default common Steam install directories
  5. User manual file browse
- Server Data Feed: Valve Steam Datagram Relay (SDR) network configuration (https://api.steampowered.com/ISteamApps/GetSDRConfig/v1?appid=730) retrieved dynamically via HTTPS (with offline backup relays if unreachable).
- Profiles:
  - Allow All Servers (no blocking)
  - Individual and multi-region blocks across all 6 SDR clusters: Middle East, Asia, Europe, North America, South America, and Oceania
  - Legacy region-only profiles: Europe Only, Middle East Only, Asia Only

## 4. Application Architecture
### Solution Structure
- GameServerBlocker.sln
  - src/GameServerBlocker.Core: Pure business logic, models, IP network parsing, and interfaces (zero WPF dependencies).
  - src/GameServerBlocker.Infrastructure: Windows Firewall COM adapter (INetFwPolicy2), HTTP data services, game locators, settings storage, file logging, process detection, and Windows startup registry service.
  - src/GameServerBlocker.Elevated: On-demand elevated IPC worker executable running with requireAdministrator to execute firewall modifications without restarting the main app.
  - src/GameServerBlocker.App: Modern WPF MVVM client using CommunityToolkit.Mvvm, custom dark title bar, system tray manager, and settings views.
  - tests/GameServerBlocker.Core.Tests: Comprehensive xUnit test suite (400 unit tests, 100% passing).

### Windows Firewall COM & Elevated IPC
- COM Interop: Directly interfaces with INetFwPolicy2 and INetFwRule for high-performance rule management (< 30 ms per operation).
- Rule Splitting: Automatically chunks large subnet lists into individual rules of <= 500 prefixes to ensure full Windows Firewall COM stability.
- Dual-Stack Support: Manages both IPv4 and IPv6 subnets in distinct rules.
- On-Demand Elevation: The client UI runs unelevated (standard user). When applying firewall changes, it communicates with GameServerBlocker.Elevated over an ACL-restricted Named Pipe IPC channel, while the elevated worker validates the command, fully qualified allowlisted executable path, and IP prefixes.

## 5. Single-Instance Enforcement
- Guard: Session-scoped mutex "Local\GameServerBlocker_SingleInstance_Mutex_9D423F8B".
- Multi-Launch Behavior:
  - If a user opens a secondary instance while the application is already running, the new process broadcasts "GameServerBlocker_RestoreWindow_Message".
  - The existing instance receives the message in its WndProc hook, unhides/restores the window, brings it to the foreground, and activates it.
  - The secondary instance terminates immediately without spawning duplicate windows or tray icons.

## 6. System Tray & Windows Startup
- Native System Tray: Built with Win32 Shell_NotifyIconW and ExtractIconW using the application's high-resolution embedded icon (zero WinForms dependencies).
- Dark Context Menu: Allows window restoration, settings opening, and clean application shutdown.
- Minimize to Tray on Close: When enabled, closing the main window hides it into the notification tray, keeping firewall rules continuously enforced in the background.
- Windows Startup: Configured via HKCU\Software\Microsoft\Windows\CurrentVersion\Run under "GameServerBlocker".
  - Launches with --minimized flag to boot silently into the system tray with an active Win32 handle, WndProc hooks, and tray icon.
  - Requires standard user privileges (no UAC prompt on boot).
  - Controlled only by the in-app Settings toggle; the installer does not create the entry. The uninstaller cleans it from every loaded user hive.

## 7. User Interface & Presentation
- Custom Title Bar: Standard OS title bars are disabled across all windows. Custom 36px dark title bar (#141722) with immersive dark mode chrome, caption buttons (Minimize, Maximize/Restore, Close), and draggable caption area.
- Main Window:
  - Left navigation rail with official game emblems (Overwatch 2, Deadlock, Dead by Daylight, Counter-Strike 2) and active-blocking / server-update status dots.
  - Top game path bar with automatic detection status, Running status pill, and "Browse..." / "Change" button.
  - Dismissible application update banner when a newer public GitHub release is available.
  - Automatic staleness banner ("Server information has updated.") with one-click "Update Settings" button when active firewall rules drift from published server ranges (checked on startup and every 12 hours for actively blocked games only, with silent tray tooltip updates and zero bottom-right popups).
  - Keyboard-accessible Server Regions table with checkbox selection, region name, location tags, and Allowed/BLOCKED/N/A status badges (enforcing that at least one available region remains allowed).
  - Matchmaking guidance tip sub-text in tip accent blue.
  - Unsaved changes indicator, "Discard" button, and primary "Apply Settings" button with busy indicator, running-game safeguard, and error feedback.
- Settings View:
  - Unified toggle button in custom title bar utility area ([Settings] / [Back]) providing instant navigation.
  - Card-based sections:
    - Startup: Start with Windows and start minimized checkboxes.
    - System Tray: Minimize to tray on close with clear explanation.
    - Application Logs: Log folder path on disk with "Open Logs" and "Copy" buttons.
    - Updates: Installed version, "Check for Updates" button, and verified GitHub Release download button when available.

## 8. Logging & Diagnostics
- Log Location: %LOCALAPPDATA%\GameServerBlocker\Logs\
- Retention Policy: Rolling file logging with automatic cleanup after 3 days or 5 MB maximum size.
- Clean Operational Logging: Pure transient view events (such as game tab switching) are suppressed from log output to keep troubleshooting logs clean and actionable.

## 9. Current Status
- Version: v1.1.0
- Build: Release (self-contained win-x64)
- Test Suite: 400 / 400 unit tests passing (0 failures, 0 warnings)
- Encoding: 100% pure ASCII verified
- Installer: Self-contained Inno Setup 6 standalone executable package with custom uninstall options and clean firewall restoration

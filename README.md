# GameServer Blocker

GameServer Blocker is a modern, lightweight Windows desktop application that gives competitive gamers direct control over match-server regions for online multiplayer games.

By dynamically managing Windows Firewall rules at the game binary level, GameServer Blocker directs your matchmaking queues to optimal regional servers without requiring VPNs, third-party subscriptions, or network engineering knowledge.

---

## Supported Games

- **Overwatch 2** (Google Cloud Platform infrastructure)
- **Deadlock** (Valve Steam Datagram Relay / SDR router network)
- **Dead by Daylight** (Amazon Web Services / AWS dedicated server infrastructure)

---

## Key Features

- **Matchmaking Guidance:** Directs your matchmaking to your preferred regions by cleanly blocking undesirable or high-ping regional clusters.
- **Real-Time Region Ping Probing:** Dual-probe engine (ICMP Echo + TCP handshake fallback) displays live round-trip latency (ms) for every server region.
- **5-Tier Gamer Quality Scale:**
  - `0 - 49 ms`: **Lime** (Pristine / local fiber connection)
  - `50 - 99 ms`: **Dark Green** (Solid competitive ping)
  - `100 - 149 ms`: **Yellow** (Playable with noticeable delay)
  - `150 - 199 ms`: **Light Red** (High cross-continental latency)
  - `200+ ms`: **Dark Red** (Severe latency / unplayable)
- **Automatic Game Detection:** Scans default directories, Windows Registry, Steam library folders, and running processes to auto-locate game binaries.
- **Unelevated Client Security:** The main graphical interface runs with standard user privileges (`asInvoker`). Elevated firewall privileges are only requested on-demand via a secure local IPC worker when applying changes.
- **Zero Impact on Non-Game Traffic:** Rules target specific game executables only. Authentication servers, friends lists, chat, and system web traffic are never blocked.
- **Native System Tray Integration:** Minimizes cleanly to the Windows notification tray with a dark-themed context menu and single-instance session management.
- **Clean Installer & Uninstaller:** Automated Inno Setup package that cleanly restores all firewall policies and user configuration upon removal.

---

## System Requirements

- **Operating System:** Windows 10 (64-bit) or Windows 11 (64-bit)
- **Runtime:** .NET 10 LTS (included in self-contained installer)
- **Permissions:** Standard user privileges (UAC prompt only when applying firewall rules or installing)

---

## Installation

1. Download the latest `GameServer Blocker vX.X.X.exe` installer from [GitHub Releases](../../releases).
2. Run the installer and follow the setup wizard.
3. Launch **GameServer Blocker** from your Start Menu or Desktop shortcut.

---

## How It Works

Modern multiplayer matchmakers automatically connect players to the server cluster with the lowest round-trip ping.

When you block a high-ping or undesirable region, the game client cannot communicate with servers in that region during matchmaking, automatically directing the matchmaker to place you in the next best available server region.

---

## Building from Source

### Prerequisites
- Windows 10/11 64-bit
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- Visual Studio 2022 / VS Code
- [Inno Setup 6](https://jrsoftware.org/isdl.php) (for building the installer)

### Build Solution
```powershell
dotnet build GameServerBlocker.sln -c Release
```

### Run Unit Tests
```powershell
dotnet test GameServerBlocker.sln
```

### Compile Release Installer
```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
```

---

## Architecture

- **`GameServerBlocker.Core`**: Domain models, scope classification, IP network parsing, and interfaces.
- **`GameServerBlocker.Infrastructure`**: Windows Firewall COM interop (`INetFwPolicy2`), data services (GCP, SDR, AWS), game locators, rolling file logging, and Windows startup registry management.
- **`GameServerBlocker.Elevated`**: On-demand elevated IPC helper for atomic Windows Firewall administration.
- **`GameServerBlocker.App`**: WPF MVVM client featuring immersive dark mode, custom title bar, system tray manager, and settings.
- **`GameServerBlocker.Core.Tests`**: Comprehensive unit test suite with 100% pass rate.

---

## License & Credits

- **Developer & Publisher:** TALAL
- **Copyright:** (c) 2026 TALAL. All rights reserved.

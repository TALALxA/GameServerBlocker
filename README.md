# GameServer Blocker

[![Release](https://img.shields.io/github/v/release/TALALxA/GameServerBlocker?color=0078D4&label=Release)](https://github.com/TALALxA/GameServerBlocker/releases/latest)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(64--bit)-blue)](https://github.com/TALALxA/GameServerBlocker)
[![Runtime](https://img.shields.io/badge/.NET-10.0%20LTS-512BD4)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/License-Proprietary-darkgray)](https://github.com/TALALxA/GameServerBlocker)

GameServer Blocker is a modern, lightweight Windows desktop application that gives competitive gamers direct control over match-server regions for online multiplayer games.

By dynamically managing Windows Firewall rules at the game binary level, GameServer Blocker directs your matchmaking queues to optimal regional servers without requiring VPNs, third-party subscriptions, or network engineering knowledge.

---

## Supported Games

- **Overwatch 2** (Google Cloud Platform infrastructure)
- **Deadlock** (Valve Steam Datagram Relay / SDR router network)
- **Dead by Daylight** (Amazon Web Services / AWS dedicated server infrastructure)
- **Counter-Strike 2** (Valve Steam Datagram Relay / SDR router network)

---

## Key Features

- **Matchmaking Guidance:** Directs your matchmaking to your preferred regions by cleanly blocking undesirable or distant regional clusters.
- **Per-Game Firewall Isolation:** Rules target specific game executables only. Authentication servers, login services, friends lists, voice chat, and general web traffic are never blocked.
- **Automatic Game Detection:** Automatically scans default paths, Windows Registry, Steam library folders, Epic Games installations, and running processes to auto-locate game binaries.
- **Server Range Update Alerts & Running-Game Safeguard:** Quietly checks actively blocked games on startup and every 12 hours while running, surfaces active/update dots in the game sidebar and tray tooltip with zero popup interruptions, and prevents conflicting rule edits while a supported game is running.
- **In-App Release Update Checker:** Checks public GitHub Releases on startup and on demand from Settings, failing silently when offline.
- **Unelevated Client Security:** The graphical interface runs strictly with standard user privileges (`asInvoker`). Elevated firewall permissions are requested on-demand only when applying changes via a secure local IPC worker.
- **Native System Tray Integration:** Minimizes cleanly to the Windows notification tray with a dark-themed context menu and single-instance session management.
- **Jargon-Free Settings:** Streamlined settings interface focused on user preferences: Windows startup, system tray behavior, and diagnostic logs.
- **Clean Installer & Uninstaller:** Automated Inno Setup package that cleanly restores all firewall policies and user configuration upon removal.

---

## System Requirements

- **Operating System:** Windows 10 (64-bit) or Windows 11 (64-bit)
- **Runtime:** .NET 10 LTS (included in self-contained installer)
- **Permissions:** Standard user privileges (UAC prompt only when applying firewall rules or installing)

---

## Installation & Download

1. Download the latest self-contained installer (`GameServer-Blocker-v1.1.0.exe`) from [GitHub Releases](https://github.com/TALALxA/GameServerBlocker/releases/latest) (no separate .NET install required).
2. Run the setup wizard and follow the on-screen instructions.
3. Launch **GameServer Blocker** from your Start Menu or Desktop shortcut.

> **Windows SmartScreen & Anti-Cheat Note:** Because solo-developer installers are not EV code-signed, Windows SmartScreen may show a prompt on first launch; click **More info -> Run anyway** after verifying the SHA-256 checksum listed on the release page. GameServer Blocker only manages standard Windows Firewall rules and never modifies, hooks, or injects into game files or memory.

---

## How It Works

Modern multiplayer matchmakers automatically connect players to the server cluster with the lowest round-trip latency.

When you block a distant or undesirable region, the game client cannot communicate with servers in that region during matchmaking, automatically directing the matchmaker to place you in the next best available server region.

---

## Building from Source

### Prerequisites
- Windows 10/11 (64-bit)
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- Visual Studio 2022 / 2026 or VS Code
- [Inno Setup 6](https://jrsoftware.org/isdl.php) (for compiling the installer)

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

- **`GameServerBlocker.Core`**: Domain models, regional definitions, IP network parsing, and interfaces.
- **`GameServerBlocker.Infrastructure`**: Windows Firewall COM interop (`INetFwPolicy2`), dynamic data feeds (GCP, SDR, AWS), game locators, rolling file logging, and Windows startup registry management.
- **`GameServerBlocker.Elevated`**: On-demand elevated IPC worker executable running with `requireAdministrator` to execute firewall changes without restarting the main app.
- **`GameServerBlocker.App`**: Modern WPF MVVM client featuring immersive dark mode, custom title bar, system tray manager, and settings.
- **`GameServerBlocker.Core.Tests`**: Comprehensive unit test suite with 100% pass rate (400 tests).

---

## License & Credits

- **Developer & Publisher:** Talal
- **Repository:** [https://github.com/TALALxA/GameServerBlocker](https://github.com/TALALxA/GameServerBlocker)
- **Copyright:** (c) 2026 Talal. All rights reserved.
- **Trademarks:** All game names and logos are trademarks of their respective owners (Blizzard Entertainment, Valve Corporation, and Behaviour Interactive). GameServer Blocker is an independent utility and is not affiliated with or endorsed by any game publisher.

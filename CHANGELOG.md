# Changelog

All notable changes to GameServer Blocker are documented in this file.

## v1.1.0 - 2026-12-26
#### New Features
- Added Counter-Strike 2 support with automatic Steam library detection across drives, live Valve relay region filtering across all 6 regions, and the official Counter-Strike 2 game emblem.
- Added active blocking and server-update status dots in the left game sidebar so you can see which games have active filters or pending server updates at a glance.
- Added an in-app update checker that notifies you when a new GameServer Blocker release is available on GitHub, plus a manual Check for Updates button in Settings.
- Switched the Windows installer to a self-contained 64-bit package with automatic upgrade detection, clean binary refresh, and no separate .NET 10 install required.

#### Improvements & Fixes
- Added quiet 12-hour background server-update checks for actively blocked games (inactive games are skipped), updating the system tray hover tooltip and sidebar status indicator with zero popup interruptions.
- Added an unsaved changes cue and Discard button beside Apply Settings, plus keyboard navigation (Tab, Space, Enter) for server region rows.
- Updated the title bar version label to read automatically from the application version.
- Updated Valve relay region mappings with the latest Middle East, European, and Asian server locations for Counter-Strike 2 and Deadlock.
- Added full support for Epic Games Dead by Daylight (DeadByDaylight-EGS-Shipping.exe), including automatic detection across moved disks and showing all valid game executables in the Browse dialog.

## v1.0.3 - 2026-11-18
#### Improvements & Fixes
- Fixed starting minimized to the system tray so the tray icon, window restore, and clean shutdown hooks activate immediately at launch.
- Fixed rapid game-switching and background server-update timing issues so status banners always stay in sync with the selected game.
- Improved Settings reliability when toggling Windows startup or copying logs to the clipboard.
- Hardened administrator helper validation, network downloads, settings persistence, and log file shutdown cleanup.

## v1.0.2 - 2026-10-25
#### Improvements & Fixes
- Hardened executable path validation in the administrator helper and cleaned up uninstaller firewall rule removal.
- Improved clipboard retry reliability when copying application logs.
- Standardized installer release filenames by version.

## v1.0.1 - 2026-10-18
#### Improvements & Fixes
- Improved firewall rule cleanup and startup reconciliation across multiple games.
- Added offline backup server relays for Deadlock and improved Settings responsiveness.
- Fixed enabling Start with Windows on fresh Windows user profiles.

## v1.0.0 - 2026-10-17
#### Initial Release
- Initial public release supporting Overwatch 2, Deadlock, and Dead by Daylight.
- Custom dark-mode desktop interface with native system tray integration, single-instance handling, Windows startup management, rolling logs, and an Inno Setup installer and uninstaller.

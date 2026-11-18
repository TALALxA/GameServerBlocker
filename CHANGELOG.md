# Changelog

All notable changes to GameServer Blocker are documented in this file.

## [1.0.3] - 2026-11-18
### Fixed
- Fixed `--minimized` startup so the hidden main window initializes its Win32 handle, `WndProc` restore/exit hooks, system tray icon, and ViewModel startup state immediately.
- Fixed `MainViewModel` disposal so `_processPollingTimer` is stopped cleanly on application exit.
- Fixed rapid game-switching and background staleness check races in `MainViewModel`, and added `CanExecute` guards on `UpdateStaleSettingsCommand`.
- Hardened `DiagnosticsViewModel` preference change handlers against async-void exceptions, reverted the startup toggle if registry registration fails, and prevented `CopyLogsAsync` re-entrancy.
- Hardened `GameServerBlocker.Elevated` IPC validation to require a non-empty, fully qualified allowlisted executable path for `ApplyProfile` and reject malformed CIDR prefixes or unknown CLI arguments.
- Fixed `OperationCanceledException` handling, chunked-stream size ceiling enforcement, and transient fallback cache poisoning across server data services (`GoogleCloudDataService`, `DeadlockSdrDataService`, `DeadByDaylightAwsDataService`).
- Fixed `JsonSettingsService.UpdateAsync` to load existing persisted settings before mutating when called prior to `LoadAsync`, and cleaned up failed `.tmp` writes.
- Fixed `Process` handle leaks in game locators and shutdown race conditions in `FileLoggerProvider`.

### Changed
- Removed dead frontend and backend code, unused XAML brushes/converters/styles, and duplicated logic across locators, HTTP feed fetching, `ScopeClassifier`, and ViewModels.
- Expanded `GameServerBlocker.Core.Tests` from 332 to 355 passing unit tests.

## [1.0.2] - 2026-10-25
### Security & Reliability
- Hardened `GameServerBlocker.Elevated` executable path validation and uninstaller firewall rule cleanup without hidden PowerShell invocations.
- Improved clipboard retry resilience in `WpfClipboardService`.
- Removed unused placeholder services and legacy settings properties.
- Isolated installer release asset naming (`GameServer-Blocker-v1.0.2.exe`).

## [1.0.1] - 2026-10-18
### Changed & Fixed
- Hardened `FirewallTransactionEngine` reconciliation and generation cleanup across multiple games.
- Added offline backup SDR relays for Deadlock and improved Settings UI responsiveness.
- Fixed Windows startup registration when the `HKCU\...\Run` key does not yet exist in fresh user profiles.

## [1.0.0] - 2026-10-17
### Added
- Initial public release supporting Overwatch 2 (Google Cloud), Deadlock (Valve SDR), and Dead by Daylight (AWS EC2).
- Custom dark-mode WPF client with native system tray integration, single-instance enforcement, Windows Task Manager startup synchronization, rolling file logs, and Inno Setup installer/uninstaller.

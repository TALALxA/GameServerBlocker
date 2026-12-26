# GameServer Blocker - Agent Guidelines & Project Rules

## 1. Project Identity & Architecture
- Application Name: GameServer Blocker
- Developer & Publisher: Talal (all assembly metadata, manifests, installers, and copyrights must specify Talal)
- Canonical Workspace Directory: c:\Users\Talal\My Projects\GameServerBlocker
- Solution File: GameServerBlocker.sln
- Target Platform: Windows 10 (64-bit) and Windows 11 (64-bit), .NET 10 LTS
- Primary Executables:
  - GameServerBlocker.exe: Unelevated WPF UI client (asInvoker)
  - GameServerBlocker.Elevated.exe: On-demand elevated IPC worker for Windows Firewall COM administration

## 2. Window Presentation & Custom Title Bar Invariant
CRITICAL: Every window in this application (both existing windows and any new windows added in the future) MUST follow the custom title bar design pattern. Standard Win32 / OS title bars must NEVER be used for any application window.

### Requirements for All Windows:
1. Window Attributes:
   - WindowStyle="None"
   - Background="{StaticResource WindowBackgroundBrush}"
   - Foreground="{StaticResource PrimaryTextBrush}"
   - FontFamily="Segoe UI Variable Text, Segoe UI, sans-serif"
   - TextOptions.TextFormattingMode="Display"
   - UseLayoutRounding="True"

2. WindowChrome:
   ```xml
   <WindowChrome.WindowChrome>
       <WindowChrome CaptionHeight="36"
                     ResizeBorderThickness="6"
                     GlassFrameThickness="0"
                     CornerRadius="0" />
   </WindowChrome.WindowChrome>
   ```

3. Outer Border (RootBorder):
   Wrap the window root in a 1px border:
   ```xml
   <Border x:Name="RootBorder"
           BorderBrush="{StaticResource CardBorderBrush}"
           BorderThickness="1"
           Background="{StaticResource WindowBackgroundBrush}">
       <Grid>
           <Grid.RowDefinitions>
               <RowDefinition Height="36" />
               <RowDefinition Height="*" />
           </Grid.RowDefinitions>
           <!-- Row 0: Title bar, Row 1: Content -->
       </Grid>
   </Border>
   ```

4. Title Bar Layout (Row 0, Height 36, Background "#141722"):
   - Left Column: Draggable caption area with window title in 12px Semi-Bold Segoe UI Variable Text, PrimaryTextBrush, Margin="14,0,0,0".
   - Right Column: Interactive utility buttons (if any, styled with TitleBarActionButtonStyle) and window caption buttons (Minimize, Maximize/Restore, Close).
   - Caption buttons MUST have WindowChrome.IsHitTestVisibleInChrome="True" and use CaptionButtonStyle and CloseCaptionButtonStyle from App.xaml.

5. Code-Behind:
   - Handle MinimizeButton_Click, MaximizeButton_Click, and CloseButton_Click.
   - In OnStateChanged: toggle Maximize vs. Restore icons and set RootBorder.Padding = new Thickness(7) when maximized (to prevent OS clipping) and Thickness(0) when normal.
   - In OnSourceInitialized: set DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ...) for Windows 10/11 dark title bar harmony.

6. No Redundant In-Window Title:
   - Do not add duplicate large title headers inside the content grid since the window title is already clearly shown in the custom title bar.

## 3. Single-Instance Enforcement & Lifecycle Messages
- Only ONE instance of GameServer Blocker is permitted to run per user session.
- Managed via session mutex: "Local\GameServerBlocker_SingleInstance_Mutex_9D423F8B".
- When a secondary instance launches:
  - It broadcasts the registered Win32 message "GameServerBlocker_RestoreWindow_Message" via HWND_BROADCAST (unless launched with --minimized).
  - The running instance intercepts this message in its WndProc hook and calls RestoreAndActivate() to unhide, restore, and focus the existing window.
  - The secondary instance immediately exits.
- Clean Shutdown & Installer / Uninstaller Signaling:
  - Listens for registered Win32 message "GameServerBlocker_Exit_Message" via HWND_BROADCAST.
  - When received, intercepts in WndProc and calls ExitApplication(), cleanly disposing the system tray icon and terminating the process.

## 4. System Tray & Windows Startup
- Native System Tray: Shell_NotifyIconW and ExtractIconW without bulky WinForms dependencies.
- Dark-Themed Context Menu: Minimal, dark-themed menu providing quick window restore, settings navigation, and application exit.
- Windows Startup: Registered in HKCU\Software\Microsoft\Windows\CurrentVersion\Run under "GameServerBlocker".
  - Launches with --minimized flag to boot quietly into the system tray.
  - Requires standard user privileges (no UAC prompt on Windows boot).
  - Owned exclusively by the in-app Settings toggle. The installer runs elevated (possibly as a different admin account) and must NOT create the startup entry.
  - The uninstaller removes the startup values from every loaded user hive (HKEY_USERS) and deletes logs/settings only for the interactive user who started the uninstall.
- Minimize to Tray on Close: Closing the main window hides it to the tray when enabled, keeping firewall rules actively enforced in the background.

## 5. Settings Screen Invariants
- Minimal UI: The Settings screen is built-in within the main application window, remaining minimal, clean, and completely free of developer/technical jargon (no CIDR, subnet counts, sync tokens, generation IDs, or raw protocol descriptions).
- Single-Page Layout:
  - Clean card-based sections: Startup preferences, System Tray behavior, Application Logs (with Open Logs and Copy buttons), and Updates (Check for Updates).
  - Settings navigation button: Unified toggle button in the custom title bar utility area ([Settings] / [Back]) providing zero cursor travel.
  - Full-Window Workspace: When opened, Settings occupies the entire window workspace (hiding the sidebar) with the unified title bar toggle and Escape shortcut.
  - Active firewall filtering state is surfaced directly on the dashboard Server Regions table and summary texts.
- No Redundant Game Paths: Game paths and browse buttons are managed in each game's top path/status bar in the main window and must NOT be duplicated in Settings.
- Log Path Visibility: The application logs directory path on disk (%LOCALAPPDATA%\GameServerBlocker\Logs) must always be clearly displayed next to the "Open Logs" button.

## 6. Multi-Game Extensibility & Unified Visual Theme
- Managed through IGameRegistry and GameDefinition.
- Currently supported games: Overwatch 2 (Google Cloud data feed), Deadlock (Valve SDR network feed), Dead by Daylight (Amazon Web Services / AWS data feed), and Counter-Strike 2 (Valve SDR network feed).
- Adding new games requires registering their GameDefinition, server data feed, and installation locator without disrupting existing game rules.
- Unified Windows Accent Blue Theme: Clean, native Windows Accent Blue (#0078D4) applied consistently across all games, region checkboxes, sidebar pills, and action buttons without runtime switching complexity.

## 7. Character Encoding Rule
- All source files (.cs, .xaml, .md, .json, etc.) MUST contain 100% pure ASCII characters.
- Never introduce non-ASCII characters or multibyte UTF-8 sequences. Always use standard ASCII equivalents.

## 8. Testing & Build Integrity
- Zero test failures permitted: All unit tests in GameServerBlocker.Core.Tests must pass 100% (currently 400 tests).
- All published outputs (publish/) must be refreshed when building or modifying application code.

## 9. Game Assets & Logo Policy
- ALWAYS use official game logos and emblems extracted directly from official game distributions (executable icon resources or official client assets).
- NEVER generate artificial, synthetic/AI, or mock logos for supported games.
- Ensure game logos are high-resolution transparent PNG assets rendered crisply inside UI badge containers.

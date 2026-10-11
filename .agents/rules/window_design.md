---
description: Enforces the custom dark title bar design across all WPF windows in GameServer Blocker.
always_on: true
---

# Window Design & Custom Title Bar Rule

Every window added to this application must follow the custom dark title bar pattern established in MainWindow.xaml and DiagnosticsWindow.xaml. Native OS/Win32 title bars are strictly disallowed.

## Key Invariants:
1. WindowStyle="None" and WindowChrome with CaptionHeight="36", ResizeBorderThickness="6", GlassFrameThickness="0", CornerRadius="0".
2. Window wrapped in 1px RootBorder with CardBorderBrush and WindowBackgroundBrush.
3. Row 0 custom title bar: Height="36", Background="#141722".
4. Left side: Title in 12px Semi-Bold Segoe UI Variable Text (PrimaryTextBrush).
5. Right side: Caption buttons (Minimize, Maximize, Close) using CaptionButtonStyle and CloseCaptionButtonStyle from App.xaml, with WindowChrome.IsHitTestVisibleInChrome="True".
6. Code-behind handlers for Minimize, Maximize, Close, and OnStateChanged icon toggle + RootBorder.Padding adjustment on maximize.
7. Pure ASCII characters only across all files.

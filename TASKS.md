# GeoQSO tasks

## Task #1 · Title Bar and Window Management — Windows 10/11

**Status** — Implemented — Awaiting External Windows 10 Verification

The previous main window used WPF UI 4.3.0's zero-height caption and separate title-bar message hook. Extending content into the title bar also removed the native system-menu style. The main window now uses WPF WindowChrome for native caption and resize hit testing, with interactive exceptions for the icon, sidebar toggle and caption buttons. The buttons issue Windows system commands and the maximized content fits inside the monitor work area.

The dedicated self-contained Windows x64 test build is under `artifacts/releases/GeoQSO-TitleBarFix-win-x64/`. Confirm caption dragging, double-click maximize and restore, drag-to-restore, Snap, resize, system menu and taskbar bounds using the ZIP on Windows 10 before closing this task.

Debug and Release builds passed with 102 tests per configuration. The portable executable and the desktop hit-test regression ran on Windows 11 build 26300 at 96 DPI. Desktop checks covered title-bar gestures, caption buttons, edge and corner hit testing, pointer resizing, the minimum size, maximized caption placement, mouse Snap, Windows arrow shortcuts, the native system menu and Alt+F4. The published window exposed localized captions in English, Georgian and Russian across Light and Dark profiles. External Windows 10, multiple monitors, and mixed DPI remain pending.

Maximize and restore preserved a live draft, its running timer, the search text and the dashboard map control in an isolated session.

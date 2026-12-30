# Build and use Desktop Time Tracker

The application uses native Windows Forms and the Windows 11 .NET Framework 4.8 runtime. It needs no browser extension, extra SDK, administrator access, or network connection.

## Build

From the repository root in PowerShell:

```powershell
.\app\build.ps1
.\build\DesktopTimeTracker.exe
```

Per-Monitor V2 DPI awareness is embedded in the executable manifest so text stays sharp on high-DPI laptop screens. Keep `DesktopTimeTracker.exe.config` beside the executable for full Windows Forms layout scaling when dragging across monitors with different zoom levels. If you use the release ZIP, extract both files before starting the app.

## Use the dashboard

- Choose **Today**, **Last 7 days**, or **Last 30 days**. The date picker lets you use an earlier end date. The weekly and monthly ranges are rolling and include the selected date.
- The ring shows each of the five most-used apps in its own color. Smaller apps share a gray segment. The bars show time by hour for a single day and by date for longer ranges; hover over any bar to see the exact time slot and tracked duration.
- Click an app in the **Apps** list to open its session history panel beside the list (showing `start – end` times, session count, and total). Click `×` or press `Esc` to collapse the panel back to the full-width Apps view. Separate visits are added together in the app total, and Microsoft Edge gets a single total across its tabs.
- On dual-monitor setups, an uncovered fullscreen game on another monitor is credited while recent controller input (XInput or WinMM) is detected, even if a browser or chat app has focus on the second monitor. Elevated or anti-cheat games that block process path queries fall back to process-snapshot identification.
- Closing the window returns to the tray and releases the dashboard. Right-click the tray icon to open the dashboard, pause tracking, or exit.
- **Settings** can start the tracker at sign-in and pause it after keyboard or mouse inactivity. The idle timeout is off by default so reading, video, and controller play still count. Tracking also pauses when Windows locks or suspends.

## Local data

Open the data folder from **Settings** or use `%LOCALAPPDATA%\DesktopTimeTracker`. The local journal contains UTC start and end timestamps, app names, and an identifier derived from the executable path. The tracker does not capture window titles, websites, keystrokes, or screenshots. It does not send the journal anywhere.

To remove your history, exit the tracker and delete the `history` folder under that data directory. To move the executable after enabling startup, disable the option first, then enable it again from the new location.

The app tracks recognized foreground windows while it is running. It may omit protected processes whose identity Windows does not expose. A hard crash can lose the active slice since the last checkpoint, which runs every 30 seconds.

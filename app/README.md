# Build and use Desktop Time Tracker

The application uses native Windows Forms and the Windows 11 .NET Framework 4.8 runtime. It needs no browser extension, extra SDK, administrator access, or network connection.

## Build

From the repository root in PowerShell:

```powershell
.\app\build.ps1
.\build\DesktopTimeTracker.exe
```

Keep `DesktopTimeTracker.exe.config` beside the executable for per-monitor display scaling. If you use the release ZIP, extract both files before starting the app.

## Use the dashboard

- Choose **Today**, **Last 7 days**, or **Last 30 days**. The date picker lets you use an earlier end date. The weekly and monthly ranges are rolling and include the selected date.
- The ring shows each of the five most-used apps in its own color. Smaller apps share a gray segment. The bars show time by hour for a single day and by date for longer ranges.
- Select an app to see its visits in the chosen range. Separate visits are added together in the app total. Microsoft Edge gets a single total across its tabs.
- Closing the window returns to the tray and releases the dashboard. Right-click the tray icon to open the dashboard, pause tracking, or exit.
- **Settings** can start the tracker at sign-in and pause it after keyboard or mouse inactivity. The idle timeout is off by default so reading, video, and controller play still count. Tracking also pauses when Windows locks or suspends.

## Local data

Open the data folder from **Settings** or use `%LOCALAPPDATA%\DesktopTimeTracker`. The local journal contains UTC start and end timestamps, app names, and an identifier derived from the executable path. The tracker does not capture window titles, websites, keystrokes, or screenshots. It does not send the journal anywhere.

To remove your history, exit the tracker and delete the `history` folder under that data directory. To move the executable after enabling startup, disable the option first, then enable it again from the new location.

The app tracks recognized foreground windows while it is running. It may omit protected processes whose identity Windows does not expose. A hard crash can lose the active slice since the last checkpoint, which runs every 30 seconds.

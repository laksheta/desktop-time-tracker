# Validation plan and results

[Project overview](../README.md)

## First milestone

Record a quick foreground switch, add separate visits from the same app, and keep the totals available after reopening the journal.

Run the repeatable checks from the repository root in PowerShell. The integration check opens two temporary test windows and sends Windows foreground and session messages. The dashboard check captures sample data to `build/dashboard.png`.

```powershell
.\app\build.ps1
.\tests\check.ps1 -Integration -Capture
```

## Results

Run on December 22, 2026 on Windows 11 Home build 26300.

| Check | Expected result | Actual result |
| --- | --- | --- |
| Release build | Compiles with warnings treated as errors | Passed |
| Visit totals and saved history | Show 60 minutes for a game and 5 minutes for Discord after an A → B → A sequence and a journal reopen | Passed |
| Checkpoints and date boundaries | Join adjacent checkpoints, preserve separate visits, clip at the selected range, and read past an interrupted journal row | Passed |
| Windows integration | Record a foreground event shorter than the two-second fallback interval and exclude a simulated lock interval | Passed. The short visit measured 0.66 seconds. |
| Dashboard | Match the local date boundaries for Today, Last 7 days, and Last 30 days and render the app usage ring | Passed. Captured the Today view at 962 × 679 with sample data. |
| Tray-mode resource sample | Observe memory and CPU with the dashboard closed | 34.0 MiB working set and 22.6 MiB private memory at 5, 10, and 15 seconds. Total CPU time was about 0.11 seconds at 15 seconds. The check used an isolated data folder. |

The icon update was verified by extracting the custom icon from the compiled Windows executable and capturing the dashboard again.

Physical sleep and resume, controller inactivity, and moving the window between monitors with different scaling are pending manual checks. The lock test uses a simulated Windows session notification.

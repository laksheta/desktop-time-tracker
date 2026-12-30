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

Run on December 30, 2026 on Windows 11 (`.NET Framework 4.8` release build, `/warnaserror /langversion:5`).

| Check | Type | Expected result | Actual result |
| --- | --- | --- | --- |
| Release build | Build | Compiles with warnings treated as errors | Passed (`build/DesktopTimeTracker.exe`) |
| Visit totals and saved history | Software test | Show 60 minutes for a game and 5 minutes for Discord after an A → B → A sequence and a journal reopen | Passed |
| Checkpoints and date boundaries | Software test | Join adjacent checkpoints, preserve separate visits, clip at the selected range, and read past an interrupted journal row | Passed |
| Dual-monitor and controller policy | Software test | Prefer an uncovered fullscreen app on another monitor only during recent controller input, keep focus on the second monitor when no controller input occurred, and count controller input against inactivity timeout | Passed |
| Stacked bar chart split | Software test | Split each slot across ranked app color buckets, group 6th+ apps into Other, and leave empty slots unsegmented | Passed |
| Windows integration | Software test | Record a foreground event shorter than the two-second fallback interval, exclude a simulated lock interval, and credit a fullscreen game over a focused browser during controller input | Passed. Short visit measured 0.65 seconds; dual-monitor controller check recorded 0.46 seconds for the game and 0.00 seconds for the browser. |
| Dashboard | Software test | Match the local date boundaries for Today, Last 7 days, and Last 30 days, keep the app history panel collapsed until an app is selected, render per-app stacked bars with hover breakdown callout, and render the dashboard with embedded PerMonitorV2 manifest | Passed. Captured the Today view at 962 × 679, 96 DPI with stacked hourly bars and per-app hover breakdown. |
| Tray-mode resource sample (Dec 22, 2026) | Software test | Observe memory and CPU with the dashboard closed | 34.0 MiB working set and 22.6 MiB private memory at 5, 10, and 15 seconds. Total CPU time was about 0.11 seconds at 15 seconds. The check used an isolated data folder. |
| Physical dual-monitor + controller gameplay | Physical hardware / manual | Fullscreen game on primary monitor is credited while playing with a real controller and Edge stays focused on the second monitor | Pending |
| Physical mixed-DPI monitor move | Physical hardware / manual | Scales cleanly and renders sharply across different DPI monitors | Passed (Dec 30, 2026). Confirmed crisp rendering on the laptop monitor and external monitor with the embedded PerMonitorV2 manifest build. |
| Physical sleep/resume | Physical hardware / manual | Tracking pauses across sleep/resume | Pending |

The icon update was verified on December 22, 2026 by extracting the custom icon from the compiled Windows executable and capturing the dashboard again. The lock test uses a simulated Windows session notification.

# Desktop Time Tracker

Desktop Time Tracker is a lightweight Windows 11 dashboard for game playtime and work app usage. It adds up the time each app has focus and stores the history on your PC.

![Desktop Time Tracker showing a daily app-usage ring, stacked hourly bars colored by app with per-app hover breakdown, and full-width ranked app list](visuals/dashboard.png)

*Dashboard screenshot with sample data.*

## Status

**v1.1.0** includes Today, Last 7 days, and Last 30 days, with a usage ring, interactive stacked hourly or daily bars colored by app (showing the per-app breakdown on hover), a ranked app list with share bars, a collapsible app session history panel (`×` or `Esc` to close), and embedded Per-Monitor V2 DPI scaling for sharp rendering across laptop and external monitors. It also detects uncovered fullscreen games on another monitor during controller gameplay (XInput and WinMM) and falls back to process snapshots for elevated or anti-cheat games. Windows validation covered quick switches, dual-monitor controller priority, lock handling, history persistence, mixed-DPI display rendering, stacked bar splits, and the dashboard. See the validation log for the checks and measurements.

Download the ZIP from [Releases](https://github.com/laksheta/desktop-time-tracker/releases/latest), extract it, and run `DesktopTimeTracker.exe`. Use the taskbar notification area icon to reopen the dashboard, pause, or exit.

## Project files

- [Build and usage](app/README.md)
- [Validation plan and results](tests/README.md)

---

**Created by** kl · [krishnalaksheta@gmail.com](mailto:krishnalaksheta@gmail.com)  
**Generated with** AI: Codex (OpenAI), Gemini (Google)

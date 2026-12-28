# Agent instructions

- Keep the root `README.md` short. Open with a brief description, embed an overview visual from `visuals/` immediately after the intro (with descriptive alt text; caption concept visuals and mockups), summarize current **Status**, and link key files under **Project files**.
- Keep detailed checks and measurements in [tests/README.md](tests/README.md). Record build, automated/integration test, and manual desktop checks separately with date, setup, and observed outcome. Report which checks you ran and which remain pending.
- Keep decisions, measurements, blockers, and next steps inside the repository so future sessions never depend on external chat history.
- When finishing a task or milestone, follow `.agents/skills/verify-and-ship/SKILL.md` to run applicable checks, update `tests/README.md` and `README.md`, commit cleanly, and push completed work to the configured remote.
- Keep Git commits focused on one coherent change. Start the subject with an imperative verb, keep the first line short, and omit the trailing period. Add a blank line and body only when reasoning or trade-offs need explanation.

## Project-specific notes

- **Stack / target:** Native Windows Forms on Windows 11 using the built-in .NET Framework 4.8 runtime (no external SDK, browser extension, or network dependency).
- **Run / build:** `.\app\build.ps1` then `.\build\DesktopTimeTracker.exe`.
- **Test / verify:** `.\app\build.ps1` and `.\tests\check.ps1 -Integration -Capture`.
- **Constraints / gotchas:** Keep `DesktopTimeTracker.exe.config` beside the executable for per-monitor DPI scaling. Local journal lives in `%LOCALAPPDATA%\DesktopTimeTracker` and must never capture window titles, URLs, keystrokes, or screenshots.

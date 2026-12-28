---
name: verify-and-ship
description: >-
  Run project checks, update validation logs and README status, commit cleanly,
  and push completed work to GitHub. Use when finishing a task, milestone, or
  deliverable in a project repository.
---

# Verify and Ship

Close out completed work cleanly so the repository accurately reflects what was built, verified, and pushed.

## Steps

1. **Run applicable checks**:
   - Run the build, unit/automated tests, simulation, or browser checks documented in `tests/README.md` and component docs.
   - Never mark physical hardware or manual checks as passed unless they were actually observed.

2. **Update `tests/README.md`**:
   - Record the date, setup or environment, check type (`Build`, `Software test`, `Simulation`, or `Physical hardware`), and observed result for each check run.
   - Leave unrun or physical checks marked `Pending`.

3. **Update visuals and root `README.md`**:
   - When the UI or physical build changed and an actual screenshot or build photo is available, save it in `visuals/` and embed it in `README.md` (clearly distinguishing real captures from concept mockups).
   - Update `## Status` with what was built and verified, and link any demo or release.
   - For hardware projects being marked complete, confirm `bom/README.md` and `schematic/ltspice/README.md` reflect the actual build and are linked from `README.md`.

4. **Review and commit**:
   - Check `git status` and `git diff` to make sure no temporary, secret, or generated files are staged.
   - Commit each coherent change with a short imperative subject line and no trailing period (add a body only when explaining reasoning or trade-offs).

5. **Push and verify remote**:
   - Push completed commits to the project's configured GitHub remote and confirm the remote branch contains them.
   - If the repository has no configured public remote, report that the push is pending.

6. **Summarize**:
   - Report concisely which checks ran (with results) and which checks remain pending.

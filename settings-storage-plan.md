# Per-user settings storage

The user requested all runtime settings under `%LOCALAPPDATA%\SerilogExplorer`. This takes priority before appearance implementation.

## Stage 23 — Move settings with preservation

**Complete.** Release Core/WPF: **321 passing tests**, including eight migration cases. Full sequential desktop acceptance: **38 passing tests** in 6m25s, with no skipped tests. Migration and destination-precedence startup/restart scenarios pass. Final artifacts are under `artifacts/acceptance/2026-12-10-stage23/`. Style-enforcer covered all 80 C# files, with the established apparent-type and multiline-expression limitations; final touched files were rechecked. Whitespace verification and diff checks pass. The first desktop run passed 37/38 tests: a template-insertion assertion read immediately after asynchronous UI Automation invocation, while the failure screenshot already showed the expected token. A bounded wait for that observable result fixes the test; no editor product change was needed.

Centralize application paths. Use the process's `LOCALAPPDATA` folder (falling back to the Windows known folder when absent) for `appsettings.json`, `viewer-settings.json`, its companion lock and atomic temporary files, and `logs\`. Packaged `appsettings.json` is only an initial seed; subsequent builds must not replace the active user copy.

At startup, create the per-user directory. If a destination exists, keep it verbatim, including invalid data; never replace it from the installation directory. If missing, atomically copy `appsettings.json` from beside the executable and copy an existing legacy `viewer-settings.json`. Never overwrite a concurrent winner. With no legacy viewer file, the existing store seeds defaults at the new location. Keep source files intact. Migration failure is an explicit startup error rather than silently creating a replacement catalog. Retries resume missing copies and preserve successful copies.

The new application reads/writes only per-user files after migration. Older binaries retain their installation-side files; edits do not synchronize between versions. Rollback retains those originals. To transfer newer edits back, first back up both locations, close both versions, and manually copy the desired settings. No automatic destructive rollback is included.

The subsequent appearance feature adds an optional `appearance` property. A pre-appearance build cannot read that new property; remove it from a backup copy when manually transferring newer catalog/history data to such a build. The retained original files require no changes for rollback.

Verify exact-byte migration, destination precedence (including invalid data), repeated startup, no legacy catalog, exclusive source locks, failed publication without partial destinations, and successful retry. Redirect only launched test processes' `LOCALAPPDATA` into fixture-owned directories, keeping real user settings/logs untouched. Update desktop fixtures, verify actual migration/restart, run full sequential suites, repository style checks and Release build, update usage, and commit locally.

## Next

The user-approved `src/icon/serilogexplorer.ico` is embedded in the executable and used by the main window. Its six sizes are 16, 24, 32, 48, 64, and 256 pixels. The WPF smoke test passes with the embedded resource, and extraction of the built executable's 32-pixel icon matches the source pixel-for-pixel. Appearance implementation and acceptance are complete in Stages 24–25 of [reading-improvements-plan.md](reading-improvements-plan.md). Light remains the default; the toolbar choice persists in per-user viewer settings. Template/filter-field work is deferred as requested while the user gains experience running the app; no scope answer is currently required.

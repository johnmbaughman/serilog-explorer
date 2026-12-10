# Automatic snapshot refresh

Authorized after Stage 13 on 2026-12-09. Tabs acceptance baseline: `06f5e5d`, 242 Core/WPF tests and 31 desktop scenarios. Commit each completed stage locally; do not push.

## Agreed behavior

- Auto-refresh is a per-tab toggle, initially off. Follow newest is a separate per-tab toggle, initially off. Background tabs continue updating independently.
- Preserve the selected entry and viewport when possible. Match an existing entry by its source position and retained raw content; continuation growth may extend that same entry. If it no longer exists after replacement/truncation/filtering, select the first matching entry and clamp the viewport. Follow newest selects and reveals the last matching entry on successful automatic updates.
- Automatic reads keep the exact definition actually loaded, including an explicitly temporary choice. Manual Refresh/Open retains current catalog-resolution rules. Automatic reads do not rewrite recent history.
- Check file metadata about once per second, off the UI thread. Read a new bounded snapshot only after a detected change. The current small-file snapshot reader remains the parser/decoder and shared-read owner; no incremental parser, retained stream, indexing, or new dependencies.
- Detect growth, shrinkage, removal/reappearance, and ordinary same-size edits/replacement using length, creation time, and last-write time. Metadata-preserving mutations can evade detection; manual Refresh remains available. A shared writer still cannot provide an atomic snapshot.
- Missing, locked, or invalidly encoded files retain the last successful snapshot and show separate automatic-update feedback. Continue checking so recovery is automatic. Avoid repeated identical error logging. Disable/close/shutdown cancels the automatic operation and suppresses late publication, including loaders that ignore cancellation. Manual and automatic reads cannot overlap in one tab.
- Preserve filters and presentation state independently across tabs. No persisted auto-refresh preference, window-wide toggle, directory following, cross-file rotation discovery, configurable cadence, large-file tail engine, or settings migration in this milestone.

## TailBlazer assessment

Inspected upstream commit [`00322c1d8aec0e93377dee2eca509d551832a9ce`](https://github.com/RolandPheasant/TailBlazer/tree/00322c1d8aec0e93377dee2eca509d551832a9ce). [`FileInfoEx.WatchFile`](https://github.com/RolandPheasant/TailBlazer/blob/00322c1d8aec0e93377dee2eca509d551832a9ce/Source/TailBlazer.Domain/FileHandling/FileInfoEx.cs) schedules recurring polling (250 ms default) and suppresses unchanged notifications. [`FileNotification`](https://github.com/RolandPheasant/TailBlazer/blob/00322c1d8aec0e93377dee2eca509d551832a9ce/Source/TailBlazer.Domain/FileHandling/FileNotification.cs) distinguishes growth, shrinkage, missing files, and reappearance based on existence/length. Its Domain project targets .NET 6 Windows/WPF and references DynamicData; its source uses Rx. The repository carries GPL version 3.

Use the general polling/change-state approach with existing .NET/WPF facilities, independently implemented for this project's immutable Serilog snapshots. No TailBlazer source is copied or linked, and no Rx/DynamicData dependency is introduced. Include timestamps in our change stamp to cover ordinary same-length edits as well as length changes. The one-second initial cadence suits full snapshot rereads of small files rather than adopting TailBlazer's segmented large-file engine.

## Stages

### Stage 14 — Change checks and automatic read ownership

Add captured file stamps, automatic-read state/cancellation, frozen-template reads, selected-entry preservation, follow selection, and separate automatic feedback. Exercise success, unchanged files, append/continuation, shrink/replacement, missing/recovery, encoding failure/recovery, filters, shared settings, manual overlap, disable/close, and ignored-cancellation late results. Keep scheduling and WPF presentation for Stage 15. Verify Core/WPF and repository style, then commit.

**Completed.** Added the pre-read handle stamp to snapshots and fresh off-thread path observations. `LogViewModel.CheckForUpdatesAsync` skips unchanged files and same-tab overlaps, freezes the loaded definition, leaves history untouched, retains filters/selection where possible, selects the latest matching entry when following, and separates recoverable automatic feedback. Generation checks plus linked cancellation suppress results after disable, disable/re-enable, or disposal even when the reader ignores cancellation. Repeated identical errors are logged once until the state changes.

Release Core/WPF build reported no warnings/errors; all **260 tests passed**, including **18 automatic-refresh cases** (`artifacts/acceptance/2026-12-09-stage14/Core.trx`, with final focused proof in `Auto-final.trx`). An initially locked normal output DLL was explicitly held by the user's running viewer; the first 16 focused cases passed in isolated output, then the user closed the viewer and the final gates used normal output. The running instance was not terminated or modified. StyleEnforcer checked all **53 repository C# files**, with ReSharper skipped, under ignored `artifacts/style/stage14/`. Findings match established apparent-type `var`, compact-block/initializer, and multiline-spacing limitations. .NET whitespace verification and Git whitespace checks pass. No scheduling or UI toggle is exposed yet; Stage 15 wires that behavior.

### Stage 15 — Per-tab controls and presentation

Connect per-tab Auto-refresh/Follow newest controls to a WPF dispatcher timer, retaining per-tab viewport position after automatic snapshot replacement or revealing the newest match when following. Stop timers and release subscriptions on tab/window disposal. Verify real desktop append/recovery/background-tab/disable/follow workflows, minimum layout, keyboard and existing regression behavior. Update usage and commit.

**Completed.** Each retained file view owns a one-second dispatcher timer that is enabled only for that tab's Auto-refresh choice. Background tabs continue checking. Automatic snapshot replacement captures/restores the grid offsets after bindings/layout settle; following selects and reveals the latest matching entry. Tab/window disposal stops timers and releases subscriptions. Manual Refresh keeps its established current-definition/first-match behavior. Usage is documented in README.

All **260 Core/WPF tests passed** (`artifacts/acceptance/2026-12-09-stage15/Core.trx`). Both real timed desktop workflows passed (`Auto-UI.trx`): append with preserved selection/viewport, explicit follow and newly arriving entries, disable across multiple nominal intervals, manual Refresh, independent background-tab choices, missing-file snapshot preservation, recovery, and continued updates in the other tab. A focused WPF rerun confirms the final spacing leaves a complete message line at 760 × 600; its direct render was inspected. StyleEnforcer checked all **55 C# files**, with ReSharper skipped, under ignored `artifacts/style/stage15/`; new findings are established apparent-type `var`/compact-initializer limitations. Whitespace verification and Git whitespace checks pass. Full desktop regression is the Stage 16 gate.

### Stage 16 — Automatic refresh acceptance

Run Release build, sequential complete Core/WPF and desktop gates, inspect current layout artifacts, record the requirement evidence and practical limits, and commit. End at the agreed automatic snapshot-refresh slice; record larger tailing ideas separately.

**Completed.** Release solution build passed with zero warnings/errors. All **260 Core/WPF tests** and all **33 desktop scenarios passed**, with no failures or skips: **293 distinct passing tests**. Evidence is under ignored `artifacts/acceptance/2026-12-09-stage16/Core.trx` and `UI.trx`. The two timed automatic-update workflows are included in the full desktop count. StyleEnforcer checked all **55 repository C# files**, with ReSharper skipped, under ignored `artifacts/style/stage16/`; findings match the established apparent-type `var`, compact-block/initializer, and multiline-spacing limitations. .NET whitespace verification and Git whitespace checks pass. The direct minimum-layout render was inspected with readable controls, grid columns, message text, and status. Generated files were not edited.

| Requirement | Acceptance evidence |
| --- | --- |
| Per-tab opt-in, initially off | Desktop initial toggle state and independent background/foreground choices; new views start with no timer enabled |
| Change detection without unnecessary reads | Captured-handle/path-stamp tests; unchanged-snapshot identity/read-count checks; append, continuation, truncation, replacement, and ordinary same-size rewrite cases |
| Frozen template and untouched history | Automatic reads survive saved rename/deletion/corrupt settings with the loaded definition; temporary provenance and byte-for-byte settings preservation; manual Refresh still follows current catalog rules |
| Retained selection and viewport | Core entry/content mapping and filters; real timed desktop append with retained selected entry and middle-of-file viewport |
| Explicit following | Newest matching selection and no-match tests; desktop follow toggle reveals current/latest arriving entries |
| Failure recovery | Real missing, locked, and invalidly encoded file tests; retained successful snapshots and separate warnings; desktop missing/reappearance while another tab continues updating |
| Ownership and stopping | Same-tab manual/automatic overlap guard, duplicate check guard, disable, disable/re-enable, disposal, and loaders ignoring cancellation; existing multi-tab close/shutdown tests; desktop disabled-state observation across multiple intervals |
| View lifecycle and usability | Timers/subscriptions released on tab/window closure; background views keep their own scheduling; WPF 760 × 600 readable-line/column checks and direct render; complete desktop regression gate |

Practical limits remain explicit: approximately one-second polling, complete in-memory rereads of changed small files, metadata-preserving mutations may be missed, shared writers do not provide atomic snapshots, and rotation follows the selected path rather than discovering another filename. No upstream TailBlazer code, new dependency, settings migration, large-file index, or persisted watch preference was introduced. Filter-triggered pause/reset and column ordering are queued below and are not current behavior.

## Next planned work

These items are now authorized and tracked in [filter-ordering-plan.md](filter-ordering-plan.md). Stage 17 implements the pause/reset and ordering portions, superseding the historical filter-preserving watch behavior above; calendar choices remain pending for Stage 18.

1. **Date pickers and filter/watch interaction** — requested 2026-12-09. Replace or supplement the current From/To text inputs with start/end date pickers whose relevant dates/range correlate with the loaded log entries, independently in each tab. Preserve the existing exact inclusive timestamp, fractional-second, offset, validation, and last-valid-filter behavior. **When filters are set, pause file watching; this applies to date pickers and every other filter control**, including search and severity choices. **Resuming watching clears all filters**: reset date/time bounds and search, restore all severity selections, and clear validation/last-valid filter restrictions. Before implementation, settle how picker selections combine with time/fractions/offsets, whether entry dates initialize/suggest/restrict the selectable range, and the pause trigger for invalid or cleared input. This is queued after automatic-refresh acceptance and is not implemented in Stages 14–16.
2. **Ordering by column headers** — allow the user to order entries by clicking column headers. **Choosing a column ordering pauses file watching. Resuming watching restores the default source-file order and clears all filters as specified above.** Keep this state independent in each tab. Plan the ascending/descending/default cycle, typed timestamp/severity comparison, selection/viewport behavior, and interaction with manual Refresh before implementation. Include success/failure/regression checks proving pause, resume, filter clearing, and restoration of file order. This is queued with the filter/date-picker work, not implemented in the automatic-refresh milestone.

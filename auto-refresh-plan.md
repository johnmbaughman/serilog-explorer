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

### Stage 16 — Automatic refresh acceptance

Run Release build, sequential complete Core/WPF and desktop gates, inspect current layout artifacts, record the requirement evidence and practical limits, and commit. End at the agreed automatic snapshot-refresh slice; record larger tailing ideas separately.

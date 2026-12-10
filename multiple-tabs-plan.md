# Multiple-file tabs

Agreed next milestone, 2026-12-09, following completed Stages 1–10. Implement incrementally, verify each stage, and commit locally without pushing.

## Behavior and boundaries

- Each file tab owns its snapshot and definition actually used, filters and last valid predicates, selection, diagnostics, errors, history warnings, loading state, and cancellation lifetime. Preserve its grid position, selected detail page, and divider position when switching tabs.
- Reads and refreshes are independent across tabs. A tab still rejects overlapping reads of its own. Closing a tab cancels its read and prevents late publication; closing the window cancels all tab and pending-open reads.
- Open retains the existing file/template selection dialog and shared catalog/history. Add a durable tab only after a successful read; cancellation or failure leaves existing tabs and their state intact. Pending opens are tracked and canceled on window shutdown.
- Duplicate detection uses normalized Windows paths, case-insensitively. For an already-open path, alert with **Switch to tab**, **Open another tab**, and **Cancel**. Switch performs no read. Open another creates an independent view using the existing tab's template choice, resolving its current saved definition before reading. It does not change the existing tab or copy its active filters. If the template is unavailable, retain existing data and report the correction needed.
- If several tabs match, target the active matching tab, otherwise the first matching tab in tab order; identify the target in the alert. Pending duplicate opens must not race into unannounced duplicates.
- At the user's explicit request, the alert includes the future-facing internal-development copy **File tail watching is available.** This milestone does **not** implement a watcher, automatic refresh, or a tail command. Current behavior remains manual Refresh; document that distinction and revisit the copy when implementing tailing or preparing public distribution.
- New tabs start with default filters. Successful Open selects the new tab. Refresh affects only the tab selected when the command starts, even if the user switches tabs while it reads.
- Tab headers identify the file, distinguish duplicate basenames, provide a close button, and expose full path/template information. Closing the active tab selects a remaining neighbor; closing the last tab leaves an empty workspace with Open available.
- Keep Ctrl+O and F5; add Ctrl+W and Ctrl+Tab/Ctrl+Shift+Tab for closing/cycling. Shared template editing never rereads tabs automatically; edits/renames/deletions retain the established next-read rules independently in each tab.
- No session restoration, tab reordering, merged timelines, live following, automatic format detection, large-file indexing, settings migration, or new dependencies in this milestone. Memory remains proportional to the in-memory snapshots retained by open tabs.

## Implementation stages

### Stage 11 — Reusable single-file viewer foundation

Extract the existing viewer state/controller into `LogViewModel` and the existing file-view UI into a reusable `LogViewerView`. Keep the application operating as one viewer with the same behavior while making the ownership boundary explicit. Reuse the Stage 10 baseline, run the existing Core/WPF and desktop proof after extraction, review C# style/XML documentation, and commit locally. Do not introduce tab behavior in this structural stage.

Implementation: extracted the file controller and its loading partial into `LogViewModel`; moved the grid, filters, details, diagnostics, and view-local resources into `LogViewerView`. The window still hosts exactly one viewer, with the existing Open/Refresh commands and settings owner. Existing controller tests follow the renamed type; no behavior assertions were removed.

**Completed.** Release build passed with zero warnings/errors; all **234 Core/WPF tests** and all **24 desktop scenarios** passed, with no skips. Desktop evidence: ignored `artifacts/acceptance/2026-12-09-stage11/UI.trx`. StyleEnforcer checked all **44 repository C# files**, with ReSharper skipped, under ignored `artifacts/style/stage11/`. Findings match the established apparent-type `var`, compact-initializer/block, and multiline-spacing limitations; the new view code has no findings. .NET whitespace verification and Git whitespace checks pass. The extracted loaded-viewer screenshot was inspected for the grid, filters, details, and status layout.

### Stage 12 — Window/tab ownership and interactions

Introduce the window-level tab collection, selected tab, Open/duplicate decisions, independent read lifetimes, close/cycle commands, and tab headers. Move file selection to the window owner and retain per-file loading/filtering/history responsibilities in the viewer. Reuse the stateless loader and shared transactional settings store. Keep separate view instances so switching tabs preserves presentation state. Add focused successful/failure/concurrency tests and desktop workflows. Verify and commit locally.

**Completed.** `MainViewModel` owns durable tabs and pending opens; `LogViewModel` owns one tab's reads and viewer state. Open publishes only successful reads. Independent command execution allows other tabs to refresh and new files to open during reads; a per-tab guard rejects overlapping reads, and a normalized-path reservation rejects repeated pending opens. Closing cancels the owning lifetime and suppresses late publication. Each native tab retains its own `LogViewerView` instance. Added close/cycle shortcuts, basename disambiguation, full path/template tooltips, an empty workspace, and the explicit duplicate dialog.

Duplicate another uses the target tab's current saved choice (or its explicitly temporary choice); Switch performs no read. A deleted/unavailable choice reports an Open error and preserves all tabs. To select a different template for an already-open path, close its existing tabs first. User-facing usage is updated in README. The requested future-facing tail text is copy only, as agreed above.

Release build passed with zero warnings/errors. All **239 Core/WPF tests** passed (`artifacts/acceptance/2026-12-09-stage12/Core-accepted.trx`), including deterministic concurrent opens/refreshes, pending duplicate prevention, close/shutdown cancellation, ignored-cancellation late results, current definitions, temporary duplicates, failure/cancel preservation, and minimum layout. All **five focused desktop tab scenarios** passed (`Tabs-accepted.trx`): independent formats/filters/selection/detail page/divider state, keyboard cycling, all duplicate actions, duplicate basenames, background close, and last-tab closure. The extra file-tab header initially left the message pane with no height at 760 × 600; reduced shell spacing and a larger initial details share restore the minimum layout. One desktop failure was a helper looking for the correctly collapsed tab strip after last-tab closure; fixed without weakening the empty-state assertions.

StyleEnforcer checked all **49 repository C# files**, with ReSharper skipped; reports are under ignored `artifacts/style/stage12/`. Reviewed findings match the established apparent-type `var`, compact-lambda/block, and multiline-spacing limitations. .NET whitespace verification and Git whitespace checks pass. XML documentation is enforced by the build. Duplicate-dialog and loaded-view screenshots were inspected; the full desktop regression and additional acceptance edge cases belong to Stage 13.

### Stage 13 — Multiple-tab acceptance

Verify two files and intentional duplicates with independent formats/filters/selections and retained presentation state; both duplicate actions and cancellation; concurrent reads; close-during-read and window shutdown; failed Open/Refresh; shared catalog/history changes; keyboard navigation; duplicate basenames; last-tab closure; minimum layout; and regression behavior. Run Release build, sequential Core/WPF and FlaUI gates, inspect screenshots, record limits and usage, and commit locally.

## Proof and stop condition

Baseline is commit `540698e`: 234 Core/WPF tests and 24 desktop cases passed at Stage 10. Preserve still-current evidence where applicable, then run focused proof for each ownership/behavior change and the relevant regression gates. Follow repository XML documentation, CommunityToolkit, and style-enforcer conventions. Stop after Stage 13 acceptance; record any unrelated ideas without implementing them.

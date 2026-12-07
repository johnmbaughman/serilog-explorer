# Serilog Explorer — Initial Start Plan

## Purpose

Build a basic working Windows desktop viewer for plain-text Serilog log files. The first release opens one file as a snapshot, lets users browse and filter entries, and shows the complete text of a selected entry.

This document records the agreed scope, implementation stages, and acceptance results for the initial milestone.

Status: the initial working-viewer milestone was accepted on 2026-12-02. All five stages are complete; the features under Deferred work remain outside this milestone.

## Confirmed decisions

| Area | Decision |
| --- | --- |
| Platform | C#, .NET 10, WPF |
| MVVM | CommunityToolkit.Mvvm |
| Observable state | Use CommunityToolkit observable-property generation and notification attributes, with partial hooks for custom behavior. |
| MVVM commands | Use CommunityToolkit `[RelayCommand]` generation with named execution guards and notification attributes. |
| UI styling | Material Design in XAML Toolkit |
| Application diagnostics | Serilog with a rolling file sink |
| Tests | xUnit and Moq |
| UI tests | FlaUI.UIA3 in a separate Windows UI test project |
| Input | Plain-text files using the exact template below |
| Loading | One file at a time, snapshot loading with manual refresh |
| Initial scale | Files of a few MB |
| First milestone | A working viewer with tests |
| Stage completion | Verify and commit each completed stage. Do not push unless explicitly requested. |
| Unrecognized content | Preserve it for inspection and report parsing warnings |
| Dogfooding | The application writes diagnostic logs using the supported template and can open those logs |

Additional packages may be introduced when a concrete implementation need requires them. Select compatible stable versions when implementation begins.

## Reference and sample decision

[serilog-ui](https://github.com/serilog-contrib/serilog-ui) is a reference for log browsing, filtering, and entry inspection. This application will use native WPF views and will not access databases in the first release.

The supplied sample was inspected at:

```text
C:\Personal\Files\source\repos\Terminal.Gui.Xtui\src\Examples\XTUICatalog\bin\Debug\net10.0\logs\XTUICatalog20260603.log
```

Its entries use a different timestamp, level, and separator format from the supplied configuration. The agreed decision is to implement the configuration template below. The supplied file is not a supported-format acceptance fixture. Application-generated logs and small synthetic fixtures will exercise the supported format.

## Supported log format

```text
[{Timestamp:yyyy/MM/dd HH:mm:ss} {Level}] : {SourceContext} : {Message:lj} {NewLine}{Exception}{NewLine}
```

Example:

```text
[2026/12/01 22:15:30 Information] : SerilogExplorer.MainViewModel : Opened log file example.log

[2026/12/01 22:15:31 Error] : SerilogExplorer.LogFileLoader : Could not open log file example.log
System.IO.IOException: Example failure.
   at Example.Method()

```

The application will configure its file sink with this exact template and daily rolling. Its own file name and location will be application-specific, rather than copying the original application's `MaiBookmarks-.log` path.

### Format constraints

- Timestamps have second precision and no timezone or UTC offset. Display and filter them as written; do not infer a timezone or convert them to UTC.
- Levels use the full Serilog names: Verbose, Debug, Information, Warning, Error, and Fatal.
- Source context may be empty. Colons and separator-like text in messages must remain intact.
- Properties supplied by enrichers are individually available only when the output template actually writes them. Do not reconstruct structured properties from ordinary message text.
- Multiline messages and exceptions have no explicit boundary between them. Preserve the full entry without claiming an exact message/exception split.
- A continuation line that exactly resembles a valid entry header is inherently ambiguous in this plain-text format. Document this limitation rather than attempting speculative reconstruction.

## First-release user workflow

1. Launch the application and see an empty viewer with an Open action.
2. Choose a supported log file through the Windows file picker.
3. Load a snapshot asynchronously while the window remains responsive.
4. Browse entries in file order in a grid showing timestamp, level, and message preview.
5. Select an entry to inspect its source context, complete multiline content, original text, and source line location.
6. Filter by selected levels, date/time bounds, and text search.
7. See matching and total entry counts, plus any parsing warning summary.
8. Refresh explicitly to replace the displayed snapshot with a newly read snapshot.

Opening a file is read-only. Loading must not modify, truncate, or exclusively lock the source file.

## Viewer behavior

### Main window

- Open and Refresh actions.
- Current file path and loading status.
- Level selection, optional start and end date/time bounds, text search, and a clear-filters action.
- A virtualized entry grid with timestamp, level, and message preview.
- A resizable details area with selectable, copyable plain text.
- Matching/total entry counts and visible parsing warnings.
- Keyboard access to controls, readable contrast, and meaningful accessible labels. Level identification must remain understandable without relying only on color.

Material Design in XAML supplies the visual theme and control styling. Detailed syntax coloring and special stack-trace presentation are deferred.

### Filtering rules

- With no filters, show all parsed entries in original file order.
- Level filtering selects exact levels rather than a minimum threshold. All six levels start selected; selecting none produces zero matches.
- Date/time bounds are optional and inclusive, entered in the log's `yyyy/MM/dd HH:mm:ss` format without timezone conversion.
- Reject malformed bounds or an invalid date/time range with a visible validation message. Keep the last valid filters applied until the inputs are corrected or cleared, including when a new snapshot loads.
- Search uses a case-insensitive literal substring match across the complete original entry, including source context and multiline content.
- Combine active filters using AND.
- Filtering does not change or discard the loaded snapshot.
- Filters persist across Open and Refresh. Preserve a selection while it remains visible; otherwise select the first match or clear details when nothing matches.
- Unrecognized content remains inspectable through the warning/details presentation even when it has no usable timestamp or level.

### Loading and failure behavior

- Read and parse away from the UI thread; publish UI state on the appropriate thread.
- Keep Open and Refresh operations serialized so an older load cannot overwrite a newer result.
- Permit reading a file that another process is writing where file-sharing permissions allow it.
- Bound each read to a snapshot boundary captured at load start so continuous appends cannot extend the operation indefinitely.
- If a file changes, is truncated, or is replaced during loading, handle the condition explicitly and preserve any retained content with an appropriate warning. Snapshot loading does not promise an atomic view of a concurrently modified file.
- Use UTF-8 as the default with BOM recognition; preserve Unicode and report decoding problems rather than silently losing content. Additional encoding selection is deferred.
- Present useful errors for missing files, denied access, and other I/O failures.
- Keep the previously loaded snapshot if a subsequent Open or Refresh fails, and make clear which file remains displayed.
- Handle empty files and files with no recognizable entries as valid results with an explanatory empty state or warning.

## Parsing design and invariants

Use a parser dedicated to the agreed template. Do not implement arbitrary template interpretation or automatic format detection.

1. Recognize a header only when its timestamp, known level, and fixed separators are valid.
2. Start a new entry at each recognized header.
3. Attach following lines to that entry until the next recognized header or end of snapshot.
4. Preserve continuation lines, blank lines, whitespace, and original entry text for inspection. Generate grid previews separately from the preserved content.
5. Retain content before the first recognized entry as unrecognized content.
6. Preserve suspicious or malformed header-like lines and report warnings without silently dropping them. Continuation placement is best effort because the format cannot distinguish every malformed header from message text.
7. Record source line locations for parsed entries and warnings.
8. Parse timestamps using the specified format and culture-independent rules.

The parser returns entries and diagnostics. It does not display dialogs, write application logs for each parsed line, or depend on WPF controls. Reading the application's own log must not create an unbounded feedback loop of diagnostic entries.

## Proposed solution structure

```text
SerilogExplorer.slnx
src/
  SerilogExplorer/             # WPF application and platform integration
  SerilogExplorer.Core/        # Entry models, parser, filtering, view models
tests/
  SerilogExplorer.Tests/       # xUnit tests and portable fixtures
  SerilogExplorer.UiTests/     # FlaUI tests of the running WPF application
```

Names are the initial implementation convention. Keep the structure small; do not add database/provider layers or plugin infrastructure for future possibilities.

### Responsibilities

| Component | Owns |
| --- | --- |
| WPF application | Startup/shutdown, theme resources, views, file picker, UI-thread integration, diagnostic logging configuration |
| Core library | Parsed entry and diagnostic models, fixed-format parsing, filter behavior, UI-independent view-model state and commands |
| File-loading component | Shared read access, snapshot boundaries, decoding, asynchronous loading, I/O error propagation |
| Tests | Parser and filter behavior, view-model state transitions, real temporary-file loading checks |

Place file-loading logic with the library where practical, keeping Windows dialogs in the WPF application. Use constructor injection at meaningful external boundaries. Introduce interfaces where they enable necessary platform separation or dependency control in tests; avoid an interface for every class.

CommunityToolkit.Mvvm supplies observable state and commands. Keep business and parsing logic out of view code-behind. Limited code-behind for view-specific behavior is acceptable.

## Application logging and dogfooding

- Configure Serilog from application configuration with the agreed template and daily rolling files in a user-writable application log directory.
- Include source context in the application's log events.
- Log useful lifecycle and operation summaries, including startup, file-load completion, and failures.
- Keep the logging destination independent of the selected input file. Selecting a file must never redirect application logging into it.
- Flush and dispose logging on orderly shutdown.
- Read the application's current log through shared file access and a fixed snapshot boundary.
- Refresh explicitly to see later events. Loading and viewing must not repeatedly log individual displayed entries.
- Use the actual Serilog formatter in a focused compatibility test so application output and parser expectations stay aligned.

The supplied enrichment configuration is context for the originating application. Additional enrichers are not required for the first viewer because their properties are not emitted individually by this template.

## Dependencies

Start with the requested frameworks and packages needed to use them:

- CommunityToolkit.Mvvm.
- MaterialDesignThemes and any required toolkit dependencies.
- Serilog, Serilog.Sinks.File, and Serilog.Settings.Configuration.
- The minimal configuration packages needed to load the application logging configuration.
- xUnit, the compatible test SDK/runner integration, and Moq.
- FlaUI.UIA3 for process-based Windows UI tests, kept in the UI test project.

Resolve exact versions and package identifiers against the .NET 10 toolchain during implementation. Avoid adding hosting, messaging, persistence, or extensibility packages without a current need.

## Test strategy

Successful-path and failure-path tests are both required for each implemented behavior with a meaningful failure mode. A failure-path test passes when the application handles the failure correctly; it is not an intentionally failing test. Assert the error or warning, preserved data, state cleanup, and recovery where applicable, rather than only asserting that an exception occurred.

### Parser tests

- All six supported levels and exact timestamp parsing.
- Source context present or empty; separator-like text in messages.
- Single-line messages, multiline messages, exceptions, and blank lines.
- Unicode text, supported line endings, and a missing final newline.
- Empty input, unrecognized leading content, malformed timestamps, unknown levels, and malformed header-like lines.
- Complete content preservation and accurate source line locations.
- Compatibility with output generated by Serilog using the configured template, including an exception event.

### Filter tests

- No filters, individual levels, and multiple selected levels.
- Inclusive date/time boundaries and invalid range validation.
- Case-insensitive search in message, source context, and multiline content.
- Combined filters and clearing filters.
- Stable file order and correct matching/total counts.

### Loading and view-model tests

- Successful Open and Refresh, empty results, and parsing warnings.
- Loading and command availability state transitions.
- File-picker cancellation leaves the current snapshot unchanged.
- Failed loads preserve the previous snapshot and show the relevant error.
- Serialized operations prevent stale results from replacing current state.
- Temporary-file tests for shared reads, snapshot boundaries, encoding, and practical I/O failure cases.

Use Moq for meaningful dependencies such as file selection or controlled loading results. Test the parser with real input text and test file behavior with temporary files rather than mocking the implementation under test.

### Required failure-path coverage

| Area | Failure scenarios | Required assertions |
| --- | --- | --- |
| Parsing | Invalid or impossible timestamps, unknown levels, missing separators, malformed header-like lines, wholly unrecognized input | No silent content loss; retained text and source locations remain inspectable; appropriate warnings; subsequent valid entries still parse |
| Decoding | Invalid UTF-8 sequences and incomplete encoded characters at the snapshot boundary | Decoding problems are reported; original file remains unchanged; no silent replacement of invalid content; prior successful snapshot remains available if decoding aborts the load |
| File access | Missing or deleted file, access denied, incompatible sharing lock, read failure | Useful error identifying the failed operation; no source-file modification; previous successful snapshot and its file identity remain displayed |
| Concurrent file changes | Append, truncation, or replacement during a read | Read respects the captured boundary; detected inconsistencies produce the defined error or warning; no hang or silent content loss |
| Date/time input | Invalid date/time text and start later than end | Visible validation; no unhandled exception; correcting the input restores normal filtering |
| Async command state | Open or Refresh fails after loading begins; repeated commands arrive during a load | Busy state always clears; command availability recovers; serialized operations cannot publish stale results |
| Recovery | A failed Open or Refresh followed by a successful retry | Retry succeeds; stale error state clears; displayed path, entries, selection, and counts are consistent |

For every loading failure, verify disposal of acquired file resources and that a subsequent operation can proceed. Use deterministic controlled dependencies for failures that cannot be reproduced reliably with real files, such as access denial or a mid-read exception; retain real temporary-file integration coverage for actual file semantics. Avoid timing-dependent sleeps and assumptions about machine permissions.

No-match searches, an empty file, and file-picker cancellation are normal outcomes, not failures. Test them separately from error handling. Add focused regression tests for defects discovered during implementation.

### Manual verification

- Build and run on Windows using the .NET 10 WPF toolchain.
- Open an application-generated log and verify rows and full details.
- Exercise search, level selection, date/time bounds, clear filters, and Refresh.
- Load a representative file of a few MB and confirm the window remains responsive and the grid scrolls smoothly.
- Verify keyboard navigation, readable theme styling, copyable details, and useful empty/error/warning states.
- Open the application's active diagnostic file and confirm snapshot loading completes while logging continues.

### Automated UI verification with FlaUI

Use a separate `SerilogExplorer.UiTests` project with FlaUI.UIA3 to test the running WPF application. Run on an unlocked, interactive Windows desktop and serialize UI scenarios. Use stable automation IDs for application controls, bounded waits for readiness, and explicit cleanup of only test-owned processes.

The foundation scenarios verify the initial shell and normal exit, plus the startup error dialog and nonzero exit when configuration is malformed. Run failure scenarios against a temporary application copy rather than editing the user's configuration. Save best-effort window screenshots and automation details for successful and failed scenarios, with failure text and reported artifact paths for diagnosis. Capture failures must not hide the original test failure.

Extend successful-path and failure-path UI coverage as later viewer stages add observable behavior. Keep parser, filtering, loading, and view-model tests as the primary focused checks; use FlaUI for integration through the real window. Screenshots support visual review and diagnosis, without claiming pixel-comparison coverage.

## Implementation stages

### Stage 1 — Runnable foundation

Create the solution, application, core library, and test project. Establish project references, compatible packages, MVVM wiring, Material Design resources, application configuration, and Serilog startup/shutdown. Verify that the application launches, writes a supported-format log, and the test project runs.

Stage 1 completed on 2026-12-01:

- Created the .NET 10 solution, WPF shell, core library, and xUnit test project with the requested frameworks and Moq available for future dependency tests.
- Configured daily rolling, shared diagnostic files under `%LOCALAPPDATA%\SerilogExplorer\logs` using the exact agreed template; verified application startup and orderly shutdown entries.
- Release build passed with zero warnings and errors; all 10 tests passed, covering logging output, configuration failures, invalid paths, directory failure, retry, file release, initial view-model state, and a WPF theme/binding/window smoke check.
- The focused WPF smoke test requires the test project to target Windows and reference the application. The core library remains independent of WPF.
- Manual visual inspection was unavailable because the Computer Use helper could not connect. The application was launched successfully and its normal shutdown was verified from the diagnostic log; visual appearance remains unverified.
- Follow-up: added FlaUI.UIA3 startup/shutdown and malformed-configuration UI scenarios, including screenshot and automation diagnostics, to support inspection without the Computer Use helper.
- Serilog sink failures after initialization retain Serilog's default best-effort semantics; startup configuration and directory failures are reported explicitly. No durable logging guarantee is claimed.
- Build, run, test, and log-location instructions are in `README.md`. Parsing and file-viewing features remain in later stages.

### Stage 2 — Parsing and snapshot loading

Implement entry/diagnostic models, the fixed-format parser, and asynchronous snapshot reading. Add successful-path and failure-path parser and file-loading tests, plus formatter-compatibility tests, before connecting the UI.

Stage 2 completed on 2026-12-02:

- Added immutable entry, diagnostic, parse-result, and snapshot models in Core, with original text and one-based inclusive line locations.
- Added the fixed-template parser, preserving multiline content, whitespace, line endings, leading unrecognized text, and malformed header-like lines. It parses culture-independent timestamps with no inferred timezone and all six full Serilog level names.
- Added cancellable asynchronous snapshot loading with read/write/delete sharing and a fixed opening byte boundary. UTF-8 is the default; UTF-8, UTF-16, and UTF-32 BOMs are recognized using strict decoders.
- Loading errors include the source path and original exception. Streams are disposed on success, failure, and cancellation; the loader carries no current-view state and supports retry.
- File length and metadata checks warn about detected changes, truncation, removal, and replacement. Same-length edits or replacements preserving metadata can evade detection; concurrent edits do not produce a guaranteed atomic snapshot. Incomplete encoded characters at the byte boundary fail explicitly rather than being silently replaced or discarded.
- Added 46 parser and loader test cases, including actual configured Serilog output while its logger remains active, repeated appends during a two-megabyte read, deterministic truncation/replacement, read and access failures, encoding errors, cancellation, resource release, and retry.
- Release regression verification passed: 56 tests in `SerilogExplorer.Tests` and 2 FlaUI tests in `SerilogExplorer.UiTests` (58 total), with no reported build warnings or errors.
- No new packages or UI behavior were introduced. UI load serialization, error presentation, and previous-snapshot retention belong to Stage 3.

### Stage 3 — Working viewer

Connect Open and Refresh to view-model state. Add the virtualized grid, details pane, file/status display, warning presentation, and error handling. Verify the complete path using the application's own log.

Stage 3 completed on 2026-12-02:

- Connected the native Windows file picker and Core snapshot loader through the view model. Open (Ctrl+O) and Refresh (F5) share a busy guard; disabled controls and an execution guard prevent overlapping loads and stale results.
- Added a read-only, virtualized timestamp/level/message grid in file order, first-line message previews, a resizable details area, and copyable complete message/exception and raw-entry text. Successful loads select the first entry and show source context and one-based line locations.
- Added current-file identity, loading status, entry/warning counts, warning summaries, detailed diagnostic line ranges, and inspectable unrecognized text. Empty and wholly unsupported files have explanatory states.
- Failed Open or Refresh retains the prior snapshot, file identity, selection, and warnings; retry clears the error on success. Canceling file selection preserves the displayed state. Closing the window cancels an active read and prevents late publication.
- Added contextual operation-summary and failure logging without logging individual displayed entries. Verified Open and Refresh against the application's own active diagnostic file.
- Added 13 view-model test cases beyond the original initial-state case, and 4 new FlaUI scenarios. Verification passed: 69 unit/in-process WPF tests and 6 FlaUI tests (75 total), with no reported build warnings or errors. Native file-dialog automation uses bounded readiness and transient-provider-error retries.
- FlaUI exercised loading, row selection, raw and multiline details, warnings, unrecognized content, refresh, cancellation, missing/invalid files, recovery, and a roughly two-megabyte file with 3,000 rows. The large-grid check verified that only a limited set of rows is realized. A clear screenshot of the loaded viewer was visually inspected.
- No packages were added. Filtering, search, date/time bounds, and matching counts remain Stage 4 work; snapshot concurrency and format limitations from Stage 2 still apply.

### Stage 4 — Filters and counts

Add exact-level selection, inclusive date/time filtering, literal text search, clear filters, and counts. Verify filter combinations, invalid input, view-model behavior, and recovery after failures.

Stage 4 completed on 2026-12-02:

- Added a validated Core filter for exact selected levels, optional inclusive date/time bounds, and an ordinal case-insensitive literal substring of the complete raw entry. Active predicates combine with AND and preserve file order and original entry objects.
- Added six level checkboxes, search and date/time inputs, Clear filters, matching/total counts, and a no-match state. All levels start selected; no selected levels is a valid zero-match filter. Search updates immediately, avoiding pending delayed input after Clear filters.
- Invalid or reversed dates display a separate validation message and retain the last valid filter. Correcting inputs or clearing restores normal filtering. Open and Refresh retain filter controls and reapply the last valid predicates to each successfully loaded snapshot.
- Filtering leaves snapshot content, warnings, and unrecognized text intact. Selection remains on a visible entry, moves to the first matching entry when necessary, and clears when no entries match. Failed file reads preserve the previous filtered view and selection.
- Added 45 filter and view-model test cases covering individual and combined predicates, exact time boundaries, literal search including source context and exceptions, culture independence, invalid-input recovery, clear behavior, selection, counts, loading, and snapshot preservation.
- Added 2 FlaUI scenarios for filter combinations and invalid-date/refresh/failure recovery. Extended the few-megabyte grid scenario to filter down to one of 3,000 rows and clear back to the complete view.
- Release verification passed with no reported build warnings or errors: 114 unit/in-process WPF tests and 8 FlaUI tests (122 total). A clear screenshot of the filtered viewer was visually inspected. No packages were added.
- Live following, additional formats, syntax highlighting, and stack-trace formatting remain deferred. Stage 5 is the remaining acceptance-verification stage.

### Stage 5 — Acceptance verification

Run the focused automated suite and Windows UI smoke checks. Exercise representative few-MB files and active-log snapshot reading. Document how to build, run, test, find application logs, and use the supported format. Record any remaining known limitations.

Stage 5 completed on 2026-12-02:

- The Release solution build passed using .NET SDK 10.0.401 on Windows, with zero warnings and errors.
- Acceptance gates passed: 115 unit/in-process WPF tests and 9 FlaUI scenarios (124 distinct tests), with no failures or skipped tests. The strengthened first-to-last scrolling check also passed as a focused repeat of the large-file scenario.
- Extended the existing WPF smoke check to verify readable, selectable complete message/raw text and Copy command availability without changing the clipboard, plus control bounds and focusability at the minimum 760 × 600 window size.
- Added a FlaUI acceptance scenario for Ctrl+O, F5, Tab and arrow navigation, keyboard resizing of the entry/details divider, and the minimum window size. Extended the few-megabyte test to navigate explicitly from the first to the last of 3,000 rows, while retaining bounded row realization.
- Visually reviewed current screenshots at the normal and minimum window sizes. Controls, full level names, selected entries, counts, warnings, and details were readable. File paths may be ellipsized, with the full path available in the tooltip.
- Product code and dependencies required no changes. This stage added acceptance evidence and documentation only.

Acceptance results:

| Requirement | Result and evidence |
| --- | --- |
| Build and launch on .NET 10/Windows | Passed: Release build, `ShellDisplaysInitialStateAndClosesNormally`, and the in-process WPF smoke check. |
| Exact-template rolling diagnostic logs | Passed: `ApplicationLoggingTests` verify rendered timestamps, level, source context, exceptions, rolling file naming, and file release. |
| Open one file and refresh a snapshot | Passed: native-dialog viewer workflow, keyboard Ctrl+O/F5, snapshot boundary and refresh tests. |
| Correct columns and complete details | Passed: parser tests, row selection, message/raw tabs, and full text selection/Copy availability. |
| Retained unrecognized content and warning locations | Passed: parser location/preservation tests and UI warning/unrecognized-text inspection, including zero-match views. |
| Levels, date/time, and text filters with correct counts | Passed: individual/combined filter tests, inclusive boundaries, malformed/reversed input, clear filters, and FlaUI recovery checks. |
| Responsive few-MB browsing | Passed: roughly two-megabyte fixtures, 3,000-row virtualized UI, filtering/clearing, first-to-last keyboard scrolling, and continued interaction within bounded waits. No frame-rate benchmark is claimed. |
| Read-only/shared access to source files | Passed: unchanged-byte assertions, shared active Serilog-file reads, deterministic writer mutations, and file-handle release checks. |
| Useful failures with prior snapshot retained | Passed: missing/locked/denied/read/encoding failures, cancellation, preserved rows/selection/path, and successful retries. |
| Own active diagnostic log without automatic feedback | Passed: the viewer opens and refreshes its active log; only explicit loads write operation summaries, and selection/display do not trigger reads or per-entry logs. |
| Success/failure tests and Windows UI checks | Passed: all 124 distinct tests, keyboard/navigation/resizing checks, minimum layout, and screenshot review. |

Reproduction commands, run sequentially so the desktop checks do not compete for focus:

```powershell
dotnet build SerilogExplorer.slnx -c Release --no-restore
dotnet test tests/SerilogExplorer.Tests -c Release --no-build --no-restore --logger "trx;LogFileName=Core.trx" --results-directory artifacts/acceptance/2026-12-02
dotnet test tests/SerilogExplorer.UiTests -c Release --no-build --no-restore --logger "trx;LogFileName=UI.trx" --results-directory artifacts/acceptance/2026-12-02
```

On a fresh checkout, run restore or omit `--no-restore` from the build first. The local acceptance run saved `Core.trx`, `UI.trx`, and the supplemental `Scroll.trx` under `artifacts/acceptance/2026-12-02`. UI screenshots and automation details are under the UI project's documented artifact directory. Generated evidence is ignored by Git and can be regenerated by running the tests.

Remaining limits are documented in the README and remain unchanged: one supported plain-text template; ambiguous header-shaped continuation lines and message/exception boundaries; timestamps without timezone information; best-effort, non-atomic concurrent-file snapshots; strict decoding failures for invalid/incomplete encoded input; in-memory loading targeted at a few MB; and best-effort application diagnostic delivery. Automated Copy validation checks selection and command availability rather than writing to or reading the system clipboard. UI tests require an unlocked interactive Windows desktop; no screen-reader audit, pixel-comparison suite, or frame-rate benchmark is claimed. Deferred features below were not included in acceptance.

## Acceptance criteria

The first milestone is complete when:

- The solution builds with .NET 10 and the WPF application launches on Windows.
- The application writes rolling diagnostic logs using the exact supported template.
- A user can open one supported log file and manually refresh its snapshot.
- Timestamp, level, and message previews are correct, with complete raw and multiline content available in details.
- Unrecognized content remains inspectable, with visible warnings and source locations.
- Level, date/time, and text filters work individually and together, with correct counts.
- File loading and browsing remain responsive for representative files of a few MB.
- Opening a file does not modify it or prevent normal logging through an exclusive lock.
- Load failures produce useful messages and preserve the previous successful snapshot.
- The application can inspect its own active log without an unbounded logging feedback loop.
- Required successful-path and failure-path xUnit tests pass, including data preservation, resource cleanup, and successful retry after loading failures; manual WPF smoke checks are recorded.

## Deferred work

- Live following, automatic refresh, and rolling-file handoff.
- Syntax highlighting and specialized stack-trace formatting.
- Additional text templates, format detection, JSON, and CLEF.
- Database access and other remote log sources.
- Multiple open files, merged timelines, and tabs.
- Arbitrary structured-property extraction and property-query languages.
- Regex search, advanced query syntax, and export workflows.
- Very large file indexing and disk-backed browsing.
- Installer and publishing pipeline.

The initial design should keep parsing independent of file loading and presentation so later work has clear ownership. It should not build abstractions or infrastructure for these deferred features in advance.

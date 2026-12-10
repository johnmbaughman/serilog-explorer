# Template formats, editor, and history

Agreed feature plan, 2026-12-06. The initial viewer's Stages 1–5 are complete; this feature continues with Stages 6–10. Verify and commit each completed stage locally. Do not push unless requested.

**Status, 2026-12-09: Stages 6–10 are complete and the template/catalog/history feature passed acceptance.** Results, coverage, and known limits are recorded under Stage 10 below.

## Outcome and boundaries

Users manage named Serilog output templates, preview their output, and select a template when opening a log. The reader uses that selection immediately. Recent files remember their template; recent files and folders persist alongside the catalog.

Keep the existing .NET 10/WPF, CommunityToolkit MVVM, Material Design, Serilog, xUnit, Moq, and FlaUI stack. Use `[ObservableProperty]`, dependent-notification attributes, and `[RelayCommand]` for observable state and commands. Extend existing parsing, snapshot-loading, and viewing responsibilities rather than adding a provider/plugin framework.

Only Serilog core components are allowed. Optional enrichment packages, custom placeholders, automatic format detection/generation, tabs, and live monitoring are outside this increment. [TailBlazer](https://github.com/RolandPheasant/TailBlazer) is a reference for future multi-file/tailing work, not a request to adopt its dependencies now.

## Settings contract

Store `viewer-settings.json` beside the executable, resolved from `AppContext.BaseDirectory`, independently of the working directory. Do not merge it into diagnostic `appsettings.json`. Changing the storage location is deferred.

```json
{
  "templates": [
    {
      "name": "Serilog default",
      "template": "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}"
    },
    {
      "name": "Serilog Explorer",
      "template": "[{Timestamp:yyyy/MM/dd HH:mm:ss} {Level}] : {SourceContext} : {Message:lj} {NewLine}{Exception}{NewLine}"
    }
  ],
  "history": {
    "files": [],
    "folders": []
  }
}
```

Each template has exactly the string properties `name` and `template`. A recent-file item has `path` (an absolute file path) and `templateName` (a catalog name, or null after deletion of its template). Folders are absolute path strings. Newest entries come first. Retain up to 20 files and 20 folders, deduplicating normalized Windows paths case-insensitively. Learn folders from successful file opens; canceled browsing does not change history. Missing files remain in history until removed or aged out.

Seed the two defaults only when the file is missing. An intentionally empty catalog remains empty. Reject corrupt JSON, invalid shapes, duplicate names, and inconsistent references without overwriting the existing file. Template names are trimmed, nonblank, and unique case-insensitively. Preserve template text exactly. Stage 6 validates the document and catalog invariants; Stage 7 adds mandatory template syntax/component/readability validation.

## Persistence and locking

- Take an exclusive Windows file handle (`FileShare.None`) on a stable companion `viewer-settings.json.lock` during every settings transaction. Close the handle after the transaction; keep the lock-file identity stable.
- Read the latest JSON under the lock and apply a targeted catalog/history change. Do not save an old whole-document copy over newer changes from another instance or a future tab.
- Detect stale edits/deletions by comparing their original template definition with the current catalog entry. Report a conflict rather than discarding someone else's edit.
- Write a unique temporary file in the same directory, flush and close it, then atomically replace the existing JSON. For first creation, use a non-overwriting move. Clean up temporary files on failure and release all handles.
- Check for detected external changes before replacement. A companion lock coordinates this application; arbitrary external editors that ignore it cannot be fully excluded during atomic replacement. Locked destinations, conflicts, denied access, and write failures leave the existing JSON intact.
- Fail promptly when another writer owns the lock; report a useful retryable error. Avoid blocking the UI indefinitely.
- Settings failures must not destroy the current viewer snapshot or silently switch storage locations. At startup, show a warning and leave existing viewing available. Editor-save failures retain the draft. History-save failures warn while keeping a successfully loaded log visible.
- Log inputs keep their existing read/write/delete sharing. Settings locking does not lock monitored logs or impose a single-file/single-instance application model.

## Catalog operations and history associations

- Add, edit, rename, delete, and clone templates, including defaults.
- Clone naming uses the base name and the lowest unused positive suffix: `Name (1)`, `Name (2)`, etc. Strip existing trailing clone suffixes rather than nesting them. Name comparisons are case-insensitive.
- Cloning opens an unsaved draft with copied template text. Saving creates the new entry; canceling the draft does not change the catalog. Save rechecks name availability under the settings lock.
- Rename updates history references in the same transaction. Deletion retains recent paths but clears their template association. Another valid template must be chosen before their next Open or Refresh.
- History references the current catalog definition by name. Template edits take effect on the next Open or Refresh. An already displayed snapshot retains the format and content used to read it until reloaded.
- Record history only after a successful file read. A readable file with zero recognized entries remains open with raw content and a warning; do not guess or switch templates.

## Template reader and validation

The component list is `Timestamp`, `Level`, `Message`, `NewLine`, `Exception`, `Properties`, `TraceId`, `SpanId`, and the core `SourceContext` property. The whitelist applies to placeholder names, not to text/data inside Message or Properties. Do not load enrichment packages or discover arbitrary custom components.

Use Serilog's parsing/rendering capabilities where appropriate, but validate separately that the reader can interpret a layout. A renderable output template is not necessarily reversible.

- Require one Timestamp, Level, and Message, with a recognizable first-line entry header. Reject missing or duplicate required components and ambiguous adjacent variable-width fields.
- Initially support the timestamp forms in the two defaults, full level names and `u3`, and the `Message:lj` form. List supported insertion variants in the editor; reject unsupported format/alignment modifiers rather than silently misreading them.
- Support optional core fields only in positions whose boundaries the reader can identify. Preserve their rendered text in details; do not promise reconstruction of arbitrary property types from plain text.
- Handle literal separators, escaped braces, optional/empty fields, newline markers, and multiline continuation text. The two exact default templates are mandatory end-to-end fixtures.
- Preserve fractional seconds and an offset when present. Display/filter wall-clock times as written without converting to UTC; retain the original timestamp representation. Permit supported timestamp forms and optional fractional seconds in filter inputs. Bounds remain exact and inclusive; do not silently round an upper bound to the end of a second.
- Keep raw text and source line locations. Preserve unrecognized content and existing best-effort multiline handling. An entry-header-shaped message line remains inherently ambiguous.
- Compile/validate before accepting a saved template or reading a file. Refresh resolves the current named definition; invalid/deleted definitions require correction or selection rather than using an unrelated default.

## Editor

Use a template list, name field, template text box, and an Insert Component list similar to Visual Studio's macro insertion UI. Include component descriptions and supported format examples. Allow ordinary literal text and separators, while rejecting unknown placeholders.

Put a read-only Sample Output display directly below the template text box. Update it as the draft changes, using Serilog's real formatter and one fixed representative sample event with core values, a multiline message, and an exception. Invalid drafts show validation feedback and cannot be saved. Preview does not read files, execute scripts, or detect formats.

Use Save and Cancel for drafts. The editor's successful changes persist immediately and update selectors; do not silently reread the currently displayed log. Keep the current timestamp/level/message grid for this increment and expose additional captured core fields in details as needed.

## Open Log workflow

Replace the current file-only selection with an Open Log dialog containing a path, Browse, a required template selector, and recent-file/folder choices. Browse continues to use the Windows file dialog.

Selecting a recent file restores its associated template if it still exists. New files can start with the viewer's current template selected; the user can change it before opening. Empty catalogs or deleted associations require choosing/creating a valid template. Update current-file identity and history only after loading succeeds. Preserve the current snapshot on errors and leave it unchanged when the dialog is canceled.

**Clarified with the user on 2026-12-07:** when saved settings are unreadable, offer clearly labeled temporary built-in templates for explicit selection rather than preventing new log viewing. Do not automatically select either temporary definition, overwrite saved settings, or persist temporary-open history. Label the resulting snapshot as temporary and require an explicit Open selection before reading again. An intentionally empty valid catalog still requires creating/selecting a saved template and does not use this fallback.

The file path and selected template form one load request. The snapshot records the definition actually used, while future Refresh resolves edits by name. Keep existing serialized loading, cancellation, filtering, source-text preservation, and useful error/warning behavior.

## Implementation stages

### Stage 6 — Settings and catalog foundation

Add immutable settings/catalog/history models, two defaults, unique names, clone drafts, targeted rename/delete/history operations, Windows locking, strict JSON validation, stale-edit protection, and atomic saves. Initialize the file at application startup without disrupting the existing viewer on a settings failure. Test success, persistence, malformed data, contention, write failures, cleanup, and retry. The editor and selected-template reader are not exposed yet.

**Completed 2026-12-06.** `ViewerSettingsStore` implements the catalog/history transactions and startup initialization. Release verification passed: 138 Core/WPF tests (23 settings-store cases) and 10 FlaUI scenarios, including first-start JSON creation and opening a log after a corrupt-settings warning. Results are in ignored `artifacts/acceptance/2026-12-06/Core.trx` and `UI.trx`. The Release build passed with two CA1062 warnings in unchanged `LogFilterTests` under the concurrently added `.editorconfig`.

The basic style tool was run on changed C# files, with ReSharper skipped. Formatting and braces were reviewed; the tool also reports disabled (`:none`) var preferences and spacing in normal multiline calls/chains. These diagnostics are not a claim of analyzer-clean acceptance. No packages were added. Catalog syntax/readability validation and wiring history into successful Open operations remain in their planned stages.

**Repository-wide style follow-up, 2026-12-06.** Checked all 24 repository C# files with StyleEnforcer and reviewed/applied its fix output, supplemented by the .NET formatter and symbol-aware field renames. Updated 18 files for `_camelCase` private fields, unnecessary `this` qualifiers, explicit local types where the type is not apparent, braces, and spacing. Retained CommunityToolkit-generated properties/commands. Added null guards to the theory inputs responsible for the two CA1062 warnings. Release build now passes with zero warnings/errors; all 138 Core/WPF tests and 10 FlaUI scenarios pass. Results are under ignored `artifacts/acceptance/2026-12-06-style/`.

The basic StyleEnforcer check still reports apparent `var` initializers permitted by `csharp_style_var_when_type_is_apparent = true:warning`, compact initializers/blocks preserved by the formatter, and whitespace in multiline calls, records, and fluent chains. These findings were reviewed rather than forcing conflicting formatting or changing `.editorconfig`. Per-file reports are under ignored `artifacts/style/after-*.json`; ReSharper was skipped. The .NET whitespace verification and Git whitespace check pass.

### Stage 7 — Template-aware reading

Add core-component/readability validation and a compiled reading description. Extend the existing parser/loader to use a selected definition while retaining the current default behavior. Preserve timestamp precision/offsets and adapt filtering as specified. Add real-Serilog compatibility fixtures and tests for supported and rejected layouts, optional fields, literals, multiline data, and failure preservation.

**Implemented 2026-12-07; the initially pending keyboard desktop acceptance passed in the Stage 8 regression run below.** Added `CompiledLogTemplate` as the owner of strict syntax/component/readability validation and an immutable compiled header reader. The parser retains its existing line scanning, raw content, source locations, and continuation handling; its constructor now accepts an explicitly compiled reader. The loader accepts the same reader and records the exact immutable definition in each snapshot. Existing overloads retain the original Serilog Explorer layout and never detect or switch formats.

The supported subset requires Timestamp first, Level before Message, literal separators between header components, Message:lj on the first line, and an entry line ending. Both exact seeded templates work. Optional SourceContext, Properties (plain or `j`), TraceId, and SpanId are captured before Message as rendered strings; NewLine and Exception follow Message. Alignment/destructuring, unknown components, duplicate fields, unsupported modifiers, multiline headers, and adjacent fields are rejected. Escaped braces and literal line endings are supported. A linear-time nonbacktracking regex engine avoids combinatorial matching across optional fields; runtime compilation limits become validation errors. Delimiters appearing inside variable-width values remain an inherent text-format ambiguity, documented alongside the existing header-shaped continuation and message/exception ambiguities. No typed property reconstruction or exception-boundary guessing was added.

Catalog reads/saves now apply the same compiler validation under the existing transaction rules; invalid existing data and failed edits are preserved. Stage 6 test fixtures now use readable layouts, while invalid-template preservation has explicit regression tests. Entry models retain exact timestamp text and an optional offset alongside the timezone-unspecified wall-clock value. The grid binds the rendered text. Filters accept slash/hyphen dates, optional 1–7 fractional digits, and an explicit signed offset; comparisons remain exact, inclusive wall-clock comparisons with no UTC conversion or end-of-second rounding. Tooltips and README examples describe the current behavior. No packages were added.

Release build passed with zero warnings/errors. All **193 Core/WPF tests passed**, including formatter compatibility for both defaults at all six severities, optional/empty fields, escaped literals, multiline/exception content, literal newline forms, culture independence, invalid layouts/headers, exact fractional bounds, settings preservation, selected-definition snapshots, cancellation, wrong-format content retention, and read-failure retry. StyleEnforcer checked all 26 repository C# files with ReSharper skipped; reports are under ignored `artifacts/style/stage7/`. Reviewed findings are the previously documented apparent-type `var`, multiline spacing/chains/records, and compact-initializer limitations. .NET whitespace verification and Git whitespace checks pass.

Desktop evidence and outstanding acceptance: **9 of 10 FlaUI scenarios passed outside the sandbox** (`UI-unrestricted.trx`), including native file selection, filtering, recovery, active-log reading, and the few-MB virtualized grid. The keyboard/navigation/minimum-window scenario timed out waiting for the Open dialog after Ctrl+O, and failed identically on a focused repeat (`Keyboard.trx`). The same isolated scenario also fails at the same point on unchanged starting commit `9751bb0` (`Keyboard-baseline.trx`), built from an ignored archive under `artifacts/stage7-baseline/`; this establishes that the observed failure is not introduced by Stage 7. Its underlying cause remains unresolved. Keyboard-driven navigation/resizing/minimum-window desktop acceptance was therefore not reached; the in-process WPF minimum-layout check passes. At that point, keyboard/desktop acceptance remained outstanding. The complete Stage 8 desktop run below subsequently passed the scenario; its earlier failure was not intentionally fixed or attributed to a product cause. Baseline restore reported NU1900 because vulnerability-feed network access was unavailable; the actual Stage 7 Release build passed with zero warnings/errors.

Result files are under ignored `artifacts/acceptance/2026-12-07-stage7/`. The initial sandbox UI run hit denied keyboard-input access; the unrestricted run is the relevant desktop result. Normal loaded-viewer screenshots were inspected: timestamps, severity, message previews, details, and counts are readable. The current Open/Refresh UI continues using the original format; template selection and history wiring remain Stage 9, and the editor remains Stage 8.

Reproduction commands (run desktop checks sequentially on an unlocked Windows desktop):

```powershell
dotnet build SerilogExplorer.slnx -c Release --no-restore
dotnet test tests/SerilogExplorer.Tests -c Release --no-build --no-restore --logger "trx;LogFileName=Core.trx" --results-directory artifacts/acceptance/2026-12-07-stage7
dotnet test tests/SerilogExplorer.UiTests -c Release --no-build --no-restore --logger "trx;LogFileName=UI.trx" --results-directory artifacts/acceptance/2026-12-07-stage7
```

### Stage 8 — Template editor and sample output

Add the catalog/editor UI, insertable components, validation, sample rendering, and all agreed draft/clone operations. Persist only valid saved changes. Verify UI behavior, canceled edits, duplicates, invalid drafts, rendering fidelity, save failures, and history references with unit tests and FlaUI.

**Completed 2026-12-07.** The viewer now exposes a modal **Templates…** editor with a saved catalog list, name/template fields, Add/Edit/Clone/Delete/Reload, and explicit Save/Cancel drafts. `TemplateEditorViewModel` owns draft state and generated CommunityToolkit properties/commands. It delegates every catalog mutation to the existing `ViewerSettingsStore`; startup and the main window share that store. The new window owns only WPF presentation, selection/caret insertion, modal lifetime, and confirmation before discarding unsaved fields. No persistence abstraction or packages were added.

`TemplateComponent.Supported` describes the twelve supported insertion variants and their positions. Native TextBox selection replacement handles insertion. `TemplatePreview` renders one fixed event with Serilog's actual formatter and invariant culture, including core properties, source context, trace/span identifiers, a multiline message, and an exception. Sample Output is directly below the template text, read-only and copyable. Layout validation reuses `CompiledLogTemplate`; invalid layouts clear the sample, name/layout errors disable Save, and valid name errors can still show the format's sample. Names are trimmed only on save; template text is unchanged.

Catalog selection and competing catalog operations are disabled during an explicit draft. Cancel restores the selected saved fields without writing. Clones are unsaved until Save. Saves and deletes update the list immediately and keep the existing transactional history-reference rules. Write failures, locking, duplicate names introduced by another instance, and stale edits report errors while retaining the draft. Invalid settings stay intact, with actions disabled until an explicit successful Reload. Closing changed/new drafts requires an explicit discard decision; previously saved changes remain persisted. Editor activity does not reload or mutate the viewer snapshot. Recent-file/folder selection and selected-template Open/Refresh remain Stage 9.

Verification passed: Release build with **zero warnings/errors**, **207 Core/WPF tests**, and **all 14 FlaUI desktop scenarios**. The desktop run includes the four new editor scenarios and the previously failing Ctrl+O/navigation/minimum-viewer scenario. No shortcut implementation was changed; this run verifies its current behavior without establishing the cause of the Stage 7 failures. Results are under ignored `artifacts/acceptance/2026-12-07-stage8/` (`Core.trx`, `UI.trx`). Desktop tests were run outside the sandbox because of the Stage 7 input restrictions.

New proof covers explicit drafts and canceled edits/clones, trimmed/duplicate names, empty catalogs, saved history references, stale edits, a concurrent clone-name collision, locked JSON/companion handles and retry, corrupt settings and recovery, exact sample output for both seeded templates, all insertion variants, caret replacement, selectable/copyable preview, disabled commands for invalid drafts, and the 900 × 680 minimum editor layout. FlaUI also verifies persistence on reopening the editor, no reread of an already displayed log, and both choices in the unsaved-draft close prompt. Normal editor and save-failure screenshots were reviewed for readable controls, sample output, and feedback. Screenshot/automation diagnostics remain best-effort; one focused diagnostic capture reported a UIA timeout without affecting scenario assertions.

StyleEnforcer checked all **33 repository C# files**, with ReSharper skipped; reports are under ignored `artifacts/style/stage8/`. Reviewed findings are the established apparent-type `var`, multiline-spacing, and compact-initializer limitations. The .NET whitespace verification and Git whitespace checks pass. Public/internal members and observable declarations have XML documentation; generated files were not edited. README documents the current editor workflow and Stage 9 boundary.

Reproduction commands (run the test projects sequentially on an unlocked Windows desktop):

```powershell
dotnet build SerilogExplorer.slnx -c Release --no-restore
dotnet test tests/SerilogExplorer.Tests -c Release --no-build --no-restore --logger "trx;LogFileName=Core.trx" --results-directory artifacts/acceptance/2026-12-07-stage8
dotnet test tests/SerilogExplorer.UiTests -c Release --no-build --no-restore --logger "trx;LogFileName=UI.trx" --results-directory artifacts/acceptance/2026-12-07-stage8
```

### Stage 9 — Open and history integration

Add the Open Log dialog and pass file/template selection into loading. Restore recent associations, persist successful reads, handle edited/deleted templates on Refresh, and preserve loaded snapshots on failures. Test both initial formats, recent paths/folders, stale files, wrong selections, settings failures, canceled selection, and restart persistence.

**Completed 2026-12-07.** Added the Open Log dialog with path entry, native Browse, a required template choice, recent files, and recent folders used by Browse. Templates can be managed from the dialog; returning from the editor or choosing Reload refreshes saved choices without loading a log. Recent-file selection restores its association; deleted associations clear the template choice. A still-valid explicit choice is preserved when the editor closes or choices reload, rather than being replaced by older file history. If that independently chosen definition is renamed, selection is cleared for explicit correction rather than switching to the older association. The current snapshot's valid named choice also initializes new-file choices even when older history names a different format. Empty catalogs remain empty and can be populated through the existing editor. Invalid settings expose only the explicitly chosen temporary built-in workflow agreed above, leaving JSON and history untouched.

`OpenLogViewModel` owns choice loading/validation and resolves the current saved definition again on acceptance. `LogOpenRequest` carries a path, immutable compiled definition, and temporary-selection provenance into the existing snapshot loader. The snapshot records the exact definition and temporary status actually used. WPF code handles only modal windows and the native file picker. MainViewModel loading was moved into a coherent partial file and retains the existing shared busy/cancellation guards, filtering, selection behavior, and prior-view preservation. There is no provider/service framework, new package, storage-location change, or settings-schema migration.

Open/Refresh update current identity and history only after reading succeeds. Readable wrong-format files remain open with raw content and parsing warnings rather than triggering detection or another template. Refresh keeps the current named definition when it still exists (even if another instance opens the same path with a different template), and follows saved history/catalog associations for renames, so edits and renames apply on the next read, and deletion requires a new Open choice even if a same-name template is later added. A history-save failure warns separately and keeps the successful snapshot visible. The viewer remembers whether history was successfully recorded for its latest read: when it was not, Refresh uses the actual loaded template name rather than reverting to an older file association. If that name has subsequently been renamed/deleted, an explicit Open choice is required. Temporary snapshots do not write history and require explicit reopening before another read.

The viewer now labels the definition actually used above the grid, including temporary provenance, and exposes optional captured Properties/TraceId/SpanId text in read-only entry details. Timestamp representations, raw data, source locations, serialized reads, exact wall-clock filtering, shared source access, and existing diagnostic behavior remain intact. README describes the current workflow, recent choices, settings recovery, wrong formats, and Refresh behavior.

Release build passed with **zero warnings/errors** and all **234 Core/WPF tests passed**. New checks cover explicit field validation, preservation of explicit/current choices across selector reloads, competing-instance recent-file changes, current-definition acceptance, recent-file associations and folders, deleted definitions, empty catalogs and editor reload, temporary settings recovery, both actual Serilog formats, edited/renamed/deleted Refresh behavior, failed reads and canceled selection, separate history warnings/retry, preservation of a newly loaded definition after a failed history update, request cancellation, and optional rendered details. The WPF smoke check includes Open Log's 680 × 600 minimum layout and required-template gating. Existing unit-test factories now use isolated real settings while retaining their original behavior assertions.

All six new desktop scenarios passed in the focused run (`OpenLog.trx`), including a real process shutdown/restart with its actual saved settings preserved, native Browse cancellation, renamed/deleted definitions, wrong selections, creating a custom template from an empty catalog and inspecting its trace field, temporary built-ins and repair, missing recent files, and a history-only write failure. The final full desktop run passed **all 20 scenarios**, with no failures or skips (`UI-verified.trx`), on the final build with the selection-preservation safeguards and shared owned-dialog waits. The first full run reported transient UIA COM timeouts while checking dialog closure even though captured screens showed the correctly loaded snapshot. Owned-dialog close waits were consolidated with bounded provider-error retries matching the existing native-dialog behavior, including closure of the nested template editor; the focused affected viewer scenario passed (`CloseWait.trx`). An intermediate full run passed 19/20 scenarios and observed one unexpected extra character in an unchanged editor test input; that scenario passed immediately on a focused repeat (`EditorRetry.trx`). No product cause for the input anomaly was established. No product shortcut or load behavior was changed for this test correction.

StyleEnforcer checked all **42 repository C# files** with ReSharper skipped; reports are under ignored `artifacts/style/stage9/`. Reviewed findings are the established apparent-type `var`, multiline chain/argument spacing, and compact-initializer limitations. .NET whitespace verification and Git whitespace checks pass. Some formatter invocations reported workspace-loading warnings; the actual Release build and tests above completed without build warnings/errors. Generated files were not edited. Normal Open Log and loaded-viewer screenshots were visually reviewed for readable selection controls, current template labels, details, and counts.

Reproduction commands (run test projects sequentially on an unlocked Windows desktop; desktop automation used an unrestricted process because of the known sandbox input restrictions):

```powershell
dotnet build SerilogExplorer.slnx -c Release --no-restore
dotnet test tests/SerilogExplorer.Tests -c Release --no-build --no-restore --logger "trx;LogFileName=Core.trx" --results-directory artifacts/acceptance/2026-12-07-stage9
dotnet test tests/SerilogExplorer.UiTests -c Release --no-build --no-restore --logger "trx;LogFileName=UI-verified.trx" --results-directory artifacts/acceptance/2026-12-07-stage9
```

The next planned task is Stage 10: complete feature acceptance and record remaining limits. No live following, tabs, format detection, optional enrichment packages, or other deferred work was introduced.

### Stage 10 — Acceptance verification

Verify the complete editor-to-file-reading workflow using both defaults and representative supported edited templates. Run Release build, success/failure unit tests, and sequential WPF/FlaUI checks; review screenshots, keyboard access, few-MB behavior, settings contention, and data preservation. Record results and known limits. Commit locally without pushing.

**Completed 2026-12-09.** This stage changes tests and acceptance documentation only. Product code and dependencies remain at Stage 9 behavior.

Added four `TemplateAcceptanceRoundTripsPreviewThroughSavedSelectionAndRefresh` cases to exercise one continuous UI workflow: clone a saved definition, inspect the actual Serilog sample, save the draft, write that exact sample to a fixture log, select the saved definition in Open Log, read it, append another event, and Refresh. Two cases keep the exact seeded template text; two use supported edited layouts with escaped literal braces, full/abbreviated levels, both timestamp forms, plain/JSON Properties, and trace/span fields. Source-byte assertions verify that reading/refreshing does not alter the fixture log. The cases also verify saved history associations and optional rendered details.

Keyboard proof in the new dialogs is behavioral: Tab from template text to the read-only sample, Alt+S to save, Esc to close the saved editor, Ctrl+O to open selection, Enter from the path input to accept the default Open button, and F5 to refresh. Existing checks additionally cover viewer/grid navigation, divider resizing, minimum layouts, and selectable text/Copy command availability without modifying the clipboard.

The first full desktop gate exposed test-fixture contamination: the application output and cached AppUnderTest folder contained an existing runtime catalog with one recent file. Copying it into fresh fixtures invalidated the empty-catalog setup and the tests that expected empty initial history. The application correctly rejected the resulting dangling references. The fixture copier now excludes root `viewer-settings.json` and its companion/temporary files while preserving settings created by that fixture across process restarts. No saved runtime file was removed or reset. The initial full run passed 21/24 cases; its three failures all followed from that copied runtime state. The three affected cases passed together (`FixtureIsolation.trx`), and SHA-256 checks confirmed the pre-existing settings in both build folders remained unchanged; hashes are recorded in ignored `RuntimeSettingsHashes.json` files under the dated acceptance directories.

Verification environment: Windows, .NET SDK **10.0.401**, .NET 10 runtime **10.0.16**. Release build passed with **zero warnings/errors**. All **234 Core/WPF tests passed** (`Core.trx`). All **four new round-trip cases passed** in a focused run (`RoundTrip.trx`); these are included in the full desktop suite, not additional distinct tests. The final full desktop gate passed all **24 scenarios**, with no failures or skips, on 2026-12-09 (`artifacts/acceptance/2026-12-09-stage10/UI-accepted.trx`). This gives **258 distinct passing tests** across the two projects. Core, focused round-trip, and fixture-isolation results are under ignored `artifacts/acceptance/2026-12-08-stage10/`. The final run also reconfirmed the existing keyboard, few-MB, failure/recovery, and real process-restart scenarios.

Acceptance evidence:

| Requirement | Evidence |
| --- | --- |
| Missing settings seed exactly two defaults; empty/corrupt data is preserved | `MissingFileSeedsDefaultsAndHasExactContract`, `EmptyCatalogRemainsEmpty`, invalid-document tests, and the startup/empty-catalog/temporary-choice desktop scenarios. |
| Catalog and recent history persist, with correct naming/clone/reference rules | Store/editor tests, `OpenLogRestoresTemplateAndHistoryAfterProcessRestart`, rename/delete desktop checks, and the four new saved-template round trips. |
| Cooperating writers cannot overwrite stale catalog edits; failed saves retain data and can retry | Independent-store stale-edit cases, lock contention, locked-destination/failed-commit cleanup tests, concurrent clone-name collision, and editor/history failure/retry desktop scenarios. |
| Editor validates readable core layouts and uses real Serilog rendering | Compiler rejection/formatter-compatibility tests, exact preview-output tests, all twelve insertion variants, invalid-draft desktop checks, and keyboard save of real preview output. |
| Both defaults and representative edited layouts read correctly through Open and Refresh | Four continuous editor/sample/save/open/refresh acceptance cases, both-format workflow tests, current-definition resolution, renamed/deleted association checks, and optional header detail inspection. |
| Data, selection, filters, and file sharing remain intact | Parser/loader success/failure/cancellation/resource tests, unchanged-byte assertions, shared active-log reads, prior-snapshot/filter retention tests, and existing desktop recovery/filter scenarios. |
| Keyboard access, readable layout, and few-MB behavior | New dialog keyboard assertions, viewer navigation/minimum-size tests, WPF minimum-layout/Copy checks, and the existing roughly two-MB/3,000-row virtualized-grid filtering/scrolling scenario. |
| No deferred features or infrastructure added | Only the acceptance test file, fixture-copy isolation, and documentation are changed in Stage 10; no product changes or packages. |

Visually reviewed current editor/sample and loaded-viewer captures for an edited layout: controls, sample placement, timestamps/offsets, level names, rows, counts, and raw multiline/exception text were readable. Long template/sample/raw lines use horizontal scrolling. The reviewed captures accompany `RoundTrip.trx`; full-run diagnostics are printed by the desktop tests.

StyleEnforcer checked all **43 repository C# files**, with ReSharper skipped. Reports are under ignored `artifacts/style/stage10/`; the new acceptance file has no reported violations. Existing apparent-type `var`, multiline chain/argument spacing, and compact-initializer findings were reviewed against `.editorconfig` and the established tool limitations. .NET whitespace verification and Git whitespace checks pass. Some formatter workspace-load warnings remain informational; build/test results above are separate gates. Public/internal XML documentation is enforced by the build, and generated sources were not edited.

Known limits remain unchanged: the documented readable subset of Serilog templates; literal delimiters/header-shaped message lines and message/exception boundaries can be ambiguous; optional fields remain rendered text rather than reconstructed property types; timestamp filtering uses exact wall-clock values; snapshots are in memory for files of a few MB and are best-effort during concurrent writes; invalid/incomplete encoding fails explicitly; the companion settings lock coordinates cooperating application instances, with only detected protection against external editors that ignore it; settings remain beside the executable and may require write access, with explicit temporary built-ins available for unavailable settings; diagnostics use Serilog's best-effort delivery. Desktop automation needs an unlocked interactive Windows session and can encounter UIA timing/input interference. No screen-reader audit, pixel-comparison test suite, clipboard read/write test, frame-rate benchmark, or disk-backed large-file proof is claimed. Live following, automatic detection, tabs/multiple files, JSON/CLEF, remote sources, export, and packaging remain deferred.

Reproduction commands (run test projects sequentially; desktop automation used an unrestricted process for input access):

```powershell
dotnet build SerilogExplorer.slnx -c Release --no-restore
dotnet test tests/SerilogExplorer.Tests -c Release --no-build --no-restore --logger "trx;LogFileName=Core.trx" --results-directory artifacts/acceptance/2026-12-08-stage10
dotnet test tests/SerilogExplorer.UiTests -c Release --no-build --no-restore --logger "trx;LogFileName=UI-accepted.trx" --results-directory artifacts/acceptance/2026-12-09-stage10
```

## Feature acceptance

- A missing settings file is seeded beside the executable with the agreed shape and two verified defaults; existing or corrupt data is never silently reset.
- Catalog operations and history survive restart, enforce naming/clone rules, and keep references consistent.
- Locks and atomic saves prevent cooperating writers from corrupting or overwriting stale settings; failures preserve data and remain retryable.
- The editor offers only core components, rejects unreadable templates, and previews their output with the actual Serilog formatter.
- Opening requires an explicit valid template and reads both default formats correctly. Editing/renaming/deleting definitions has the agreed effect on history and Refresh.
- Raw data, locations, filtering, source sharing, loading serialization, and prior-snapshot preservation continue to work.
- Success and failure tests pass at every stage, including appropriate UI verification. No deferred tabs, live following, detection, optional enrichers, or plugin infrastructure are introduced.

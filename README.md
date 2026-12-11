# Serilog Explorer

A .NET 10 WPF viewer for plain-text Serilog files. Open a file as a snapshot, browse, filter, and order entries, and inspect complete messages, exceptions, raw text, source locations, and parsing warnings. Uses CommunityToolkit MVVM, Material Design in XAML, and Serilog, with xUnit/Moq and FlaUI tests.

See [the initial plan](initial-start-plan.md) for scope and acceptance criteria.

The initial working-viewer milestone passed acceptance on 2026-12-02: a Release build with zero warnings/errors and 124 passing tests. The plan records the requirement-by-requirement evidence, reproduction commands, and remaining limits.

The template catalog/editor/history milestone passed acceptance on 2026-12-09: 234 Core/WPF tests and 24 desktop scenarios (258 distinct tests), with a Release build reporting zero warnings/errors. The [template formats plan](template-formats-plan.md) records the acceptance matrix, reproduction commands, and known limits.

The multiple-file tab milestone passed acceptance on 2026-12-09: 242 Core/WPF tests and 31 desktop scenarios (273 distinct tests). See the [multiple-tabs plan](multiple-tabs-plan.md) for decisions, acceptance evidence, and remaining limits.

Per-tab automatic refresh and Follow newest passed acceptance on 2026-12-09: 260 Core/WPF tests and 33 desktop scenarios (293 distinct tests), with a Release build reporting zero warnings/errors. The [automatic-refresh plan](auto-refresh-plan.md) records the TailBlazer assessment, evidence, limits, and next planned filter/date-picker/sorting work.

The combined filter/watch reset, column-ordering, and calendar/time popup milestone passed acceptance on 2026-12-09: 293 Core/WPF tests and 36 desktop scenarios (329 distinct tests), with a clean Release build. See the [filter and ordering plan](filter-ordering-plan.md) for evidence, controls/precision rules, and queued reading/theme/template work.

## Build, run, and test

Requires Windows and the .NET 10 SDK with WPF build support (or Visual Studio with the .NET desktop development workload).

```powershell
dotnet build SerilogExplorer.slnx -c Release
dotnet run --project src/SerilogExplorer -c Release
dotnet test SerilogExplorer.slnx -c Release
```

Tests include an STA-thread WPF smoke check for theme/bindings, minimum layout, and selectable text/Copy command availability, so the test suite also requires Windows. The Copy check does not change the clipboard.

## Using the viewer

1. Choose **Open** (Ctrl+O). In **Open Log**, enter a path or use **Browse…**, choose its required output template, then choose **Open**. A successful read creates and selects a new file tab.
2. Browse the timestamp, level, and message preview columns. The grid preserves file order and virtualizes rows for files of a few MB.
3. Select a row to inspect its complete message and exception text, source context, optional captured core fields, and line range. The **Raw entry** tab shows the original entry. Detail text is read-only and can be selected and copied.
4. Inspect the **Warnings** and **Unrecognized text** tabs when the file contains unsupported or malformed content. Empty and wholly unrecognized files have explanatory states.
5. Choose **Refresh** (F5) to take a new snapshot in the active tab. Successful reads select the first matching entry in that tab. A failed Open creates no tab; failed Refresh keeps that tab's previous snapshot and selection. Canceling Open Log leaves the workspace unchanged. Canceling Browse returns to the selection dialog without opening or recording a file.

Each tab reads independently, with one read at a time per tab. Other tabs and Open stay usable during a read. Refresh always targets the tab selected when it starts. Closing a tab cancels its read; closing the window cancels all tab and pending-open reads. The entry list and details area can be resized with their divider. Reading is read-only and allows another process to continue writing. Automatic updates are optional in each tab.

### File tabs

- Each tab keeps its own snapshot, template actually used, filters, selected entry, detail page, divider position, and operation feedback. New tabs start with default filters. Use **Ctrl+Tab** and **Ctrl+Shift+Tab** to cycle files; use the tab's close button or **Ctrl+W** to close it. Closing the last tab leaves Open available in an empty workspace.
- Headers distinguish files with the same basename. Hover over a tab for its full path and loaded template. Tabs are kept only for this window; they are not restored after restart. Each open snapshot consumes memory.
- Opening an already-open path shows **Switch to tab**, **Open another tab**, and **Cancel**. Switch does not reread. Open another uses the identified existing tab's template choice, resolving its current saved definition, and creates an independent tab with default filters. If several tabs match, the active match is targeted, otherwise the first match in tab order. Path comparisons are normalized and case-insensitive; hard-link aliases are not detected.
- To choose a different template for an already-open path, close its existing tabs first, then Open with the new choice. This also applies after deleting its definition or repairing temporary settings. An intentional duplicate of a temporary tab retains that temporary choice and does not save history.
- A second request for a file whose first Open is still pending reports that it is already opening. Wait for its tab before opening an intentional duplicate.

### Automatic updates and following

- Enable **Auto-refresh** above a tab's grid to check its path about once per second. It starts off in every new tab. Background tabs keep checking independently; unchanged files are not reread. Closing a tab or the window stops its checks.
- Setting or editing any filter pauses that tab's watching, including search, date/time bounds (even invalid input), and severity checkboxes. Clear filters and column-header ordering also pause active watching. A message explains the pause. Other tabs keep their own choices.
- Enabling/resuming Auto-refresh clears search and both date/time bounds, clears validation and previous filter restrictions, restores **all six log levels**, and returns entries to source-file order. The separate Follow newest choice is retained.
- Automatic updates preserve the selected entry and scroll position when possible. If replacement or truncation removes that entry, the first entry is selected and the viewport is clamped to available content.
- Enable **Follow newest** separately to select and reveal the last matching entry after automatic updates. It starts off and is available while Auto-refresh is enabled. Turn it off to inspect earlier entries without automatic scrolling.
- Automatic reads use the exact template definition already loaded, including temporary built-ins. Saved edits, renames, and deletions do not change an automatic read's format. **Refresh** still resolves the current saved definition and selects the first matching entry. Automatic reads do not rewrite recent history.
- Missing, locked, or invalidly encoded files keep their last successful snapshot and show separate automatic-update feedback. Checking continues so a repaired/recreated file can recover automatically. Disable Auto-refresh to stop an in-flight automatic read; late results are ignored.
- This is metadata polling plus complete snapshot rereads for small files. Growth, shrinkage, removal/reappearance, and ordinary same-size edits/replacements are detected using byte length and timestamps. Changes that preserve all observed metadata may be missed; use manual Refresh when needed. The reader follows the chosen path, so a rotated file under a different filename requires Open. Files remain in-memory snapshots rather than an incremental large-file tail index.

See the [automatic-refresh plan](auto-refresh-plan.md) for the TailBlazer assessment, implementation stages, acceptance evidence, and queued date-picker work.

### Column ordering

Click **Timestamp**, **Level**, or **Message** to order ascending; click the same header again for descending and once more for source-file order. A different header starts ascending. Timestamp ordering uses the parsed wall-clock value without timezone conversion; Level uses Verbose through Fatal severity; Message compares complete text case-insensitively with ordinal rules. Equal keys keep source-file order.

Choosing an ordering pauses active watching. Sorting preserves a visible selected entry and stays independent in each tab. Filters and manual Refresh retain the chosen ordering; enabling Auto-refresh clears filters, restores all log levels, and resets ordering to source-file order. See the [filter and ordering plan](filter-ordering-plan.md) for the current milestone.

### Open Log, templates, and recent history

The file path and template are one load request. The viewer shows the definition actually used above the grid, with the timestamp representation from the source, including fractional seconds and offsets when present. Both **Serilog default** and **Serilog Explorer** formats are supported, along with saved layouts accepted by the template editor.

- Select a **Recent file** to restore its path and current template association. A deleted association leaves the template unselected; choose another valid definition before opening. Missing files remain in history and produce an ordinary load error without changing the current snapshot.
- Select a **Recent folder** to use it as Browse's starting directory. Choosing a folder or canceling Browse does not update history.
- New file choices can start with the current viewer template selected. On a fresh start, Serilog Explorer is preselected only if that named catalog entry exists. An empty catalog stays empty: use **Templates…** inside Open Log to create a definition, then select it. **Reload** rereads the catalog and history; closing the template editor also refreshes the choices.
- Successful reads, including readable files with no recognized entries, update recent files/folders only after the read succeeds. The latest 20 of each persist beside the catalog and survive restart. Paths are normalized and deduplicated case-insensitively. Failed reads and canceled selections preserve history.
- **Refresh** resolves the current named definition, using the saved association to follow renames, so edits and renames take effect on the next read. A different recent-file template chosen in another instance does not replace this viewer's still-valid named definition. Deletion requires a new explicit choice through Open. The displayed snapshot keeps its original definition/content until a read succeeds; changing templates in the editor never rereads the log automatically.
- A wrong template can produce zero parsed entries. Inspect retained raw content and warnings, close its file tabs, then reopen with the correct template; the viewer never guesses or switches formats.

A history-save failure shows a separate warning while leaving the successfully loaded log visible. If its association could not be saved, Refresh uses the name actually loaded rather than reverting to older history; after a subsequent rename or deletion, use Open to choose again.

When settings are unreadable, Open Log offers the two clearly labeled **temporary built-in** choices. Neither is automatically selected. Choosing one explicitly keeps saved settings untouched and does not record history. The viewer labels that snapshot as temporary; Refresh requires another explicit Open selection. After repairing settings, use Reload/Open to choose a saved catalog definition. An intentionally empty valid catalog does not use this fallback.

### Filtering and search

- Select exact levels with the six checkboxes. All levels start selected; deselecting all produces zero matches. Selecting Error does not implicitly include Fatal or any other level.
- Use the subtle **calendar icon at the right of From/To** to open a calendar with hour (00–23) and minute (00–59) choices. From starts at the chosen minute; To includes that entire minute, including fractional seconds. Blank bounds stay unrestricted until **Apply**. **Cancel**, Escape, or clicking outside leaves the current bound unchanged; **Clear** removes that bound.
- A blank or invalid bound's popup starts from the earliest From/latest To timestamp recognized in the complete loaded log, even when entries are out of chronological order or filtered. The displayed log range is guidance; outside dates are allowed. If the selected template recognizes no timestamps, the popup explains that and uses today's date only as an unapplied draft starting point. Opening or editing a draft does not pause watching; applying a changed bound does.
- You can type minute bounds as `yyyy/MM/dd HH:mm` or `yyyy-MM-dd HH:mm`. Existing typed bounds with seconds still accept one to seven fractional digits (for example `.123`) and an optional signed offset (for example ` +05:30`). Those second-level bounds remain exact: a whole-second To does not include later fractions. Bounds compare wall-clock values as written, without timezone conversion. Applying the popup replaces any existing exact bound with the chosen minute-level value.
- Search for a case-insensitive literal substring of the complete raw entry, including its source context, level, timestamp, multiline content, and exception text. Whitespace is literal; regular-expression characters have no special meaning.
- Active filters combine with AND. Filtering retains the chosen column ordering (source-file order by default) and does not change the loaded snapshot, diagnostics, or unrecognized text.
- The status shows matching / total parsed entries and the total warning count. A zero-match view clears entry details and explains that no entries match; warnings and unrecognized content remain inspectable in their tabs.
- Invalid dates or a reversed range show a validation message and keep the last valid filters applied. Correct the inputs or use **Clear filters** to recover. If a new snapshot loads while the inputs are invalid, the last valid filters apply to the new data.
- **Clear filters** restores all levels, removes both bounds and the search text, and clears filter validation. Filters remain active across Refresh and tab switches; new tabs start with default filters. Selection is preserved while its entry remains visible; otherwise the first matching entry is selected, or details are cleared if nothing matches.

### Core parsing and snapshot loading

`new LogParser().Parse(text)` recognizes the original Serilog Explorer template and returns immutable entries and diagnostics. Pass a `CompiledLogTemplate` to the parser constructor to read another supported layout. Entries include timestamp, level, source context, complete message/continuation text, raw text, and one-based inclusive line ranges. Text before the first valid header is retained as `UnrecognizedText`; malformed header-like lines remain in the content with warnings. Original whitespace and line endings are preserved. Timestamp values retain timezone-unspecified wall-clock time; `TimestampText` retains the exact source representation and `TimestampOffset` retains any explicit offset. A valid header-shaped line inside a message starts another entry because this text format is ambiguous.

`await new LogSnapshotLoader().LoadAsync(path, cancellationToken)` opens, reads, decodes, and parses away from the caller's UI thread. It opens read-only with read/write/delete sharing and reads at most the byte length captured when the file is opened. It recognizes UTF-8, UTF-16, and UTF-32 BOMs, defaulting to UTF-8 without a BOM. Invalid or incomplete encoded characters fail explicitly through `LogFileLoadException`, which includes the file path and original exception. Cancellation remains an `OperationCanceledException`. Decoded text excludes the BOM; snapshot byte counts include it.

Detected length, timestamp, or path metadata changes produce a warning alongside retained text. This is a best-effort snapshot, not a transaction: same-length edits or replacements preserving metadata can evade detection, and concurrent edits can produce mixed content. A partial encoded character at the captured boundary fails decoding and can be retried after the writer finishes. The loader holds no current-view state; the view model serializes UI loads and retains the previous successful snapshot on failure.

The loader is intended for files of a few MB and uses in-memory byte and text buffers. Files exceeding the runtime byte-array limit are rejected before allocation; there is no disk-backed large-file support.

### FlaUI UI tests

`SerilogExplorer.UiTests` uses FlaUI.UIA3 to launch and inspect the real application. It covers startup and shutdown, configuration errors, native file selection, row selection and detail tabs, refresh, failed reads and recovery, empty/unrecognized files, filter controls and counts, invalid-date recovery, filtering and keyboard scrolling through a few-megabyte virtualized grid, keyboard shortcuts/navigation, divider resizing, minimum window size, reading the viewer's active diagnostic log, template editing, Open Log/native browsing, selected formats, real process-restart history, edited/deleted associations, and settings/history-save recovery. The project builds and copies the application automatically; each test runs a temporary copy so configuration failure tests leave the built application unchanged.

Run UI tests on an unlocked, interactive Windows desktop. They open windows and briefly bring them to the foreground. Tests run serially within the UI test project and close only the processes they launch. Screenshots can be affected by other windows covering the app, so avoid interacting with the desktop while they run.

For acceptance, run the two test projects sequentially using the commands below so the desktop checks do not compete for focus.

```powershell
# Unit tests and the in-process WPF smoke check
dotnet test tests/SerilogExplorer.Tests -c Release

# Process-based FlaUI UI tests
dotnet test tests/SerilogExplorer.UiTests -c Release --logger "console;verbosity=normal"
```

Each UI scenario writes its result and best-effort `window.png` and `automation.txt` diagnostics under `tests/SerilogExplorer.UiTests/bin/<configuration>/net10.0-windows/artifacts/ui-tests/<scenario>-<id>/`. Failures also write `failure.txt`. The test output prints the artifact directory and reports capture problems without replacing the original test failure. Generated artifacts are ignored by Git. These checks complement manual visual review; they are not pixel-comparison tests.

## Template catalog and editor

The template catalog and recent-path history are stored in `%LOCALAPPDATA%\SerilogExplorer\viewer-settings.json`. A missing file is initialized with **Serilog default** and **Serilog Explorer** templates and empty file/folder history. Existing files, including intentionally empty catalogs, are preserved. Invalid settings produce a warning while the existing viewer remains usable. The [template formats plan](template-formats-plan.md) records implementation and verification status.

On the first launch using per-user storage, existing `viewer-settings.json` and `appsettings.json` beside the executable are copied only when the corresponding per-user destination is missing. Originals are retained. Existing per-user files always win, even if invalid; repair them at the per-user location. If migration cannot copy a file, startup reports the error and leaves the source intact so you can resolve the access problem and retry. The packaged `appsettings.json` supplies initial defaults, but later builds do not replace the active user copy. Installation-side copies and older application versions do not synchronize later edits. The [storage plan](settings-storage-plan.md) describes preservation and rollback.

The Core settings store supports adding, editing, renaming, deleting, and preparing unsaved template clones. Rename/delete operations maintain history associations; successful-open history can retain the latest 20 files and 20 folders. Each transaction reads current data under an exclusive companion `.lock` handle and saves through an atomic replacement. Stale template edits and failed saves preserve existing data. External programs that ignore the companion lock can still race a replacement; detected changes are rejected.

Choose **Templates…** in the viewer to manage the catalog:

1. Select a saved template to inspect its name, output text, and **Sample Output**. Choose **Edit** to change it, **Add** for a new draft, or **Clone** for an unsaved copy with the lowest available numeric suffix.
2. Edit the name and template. **Insert component** inserts the selected supported variant at the caret or replaces selected text; its description explains the format and allowed position. Literal separators and escaped braces can be typed directly.
3. Sample Output sits directly below the template text and updates using Serilog's real formatter and a fixed event with a multiline message, exception, source context, properties, and trace/span identifiers. It reads no files. Output is read-only and selectable/copyable.
4. **Save draft** persists a valid, uniquely named definition immediately. Names are trimmed and compared case-insensitively; template text is preserved exactly. Invalid syntax, unreadable layouts, and duplicate names show feedback and disable Save. A syntax-invalid draft clears the sample rather than retaining obsolete output.
5. **Cancel draft** discards the current draft. Saved definitions remain selectable only when no draft is open. Closing the editor or pressing Esc prompts before discarding changed or new drafts; previously saved changes remain saved.
6. **Delete** immediately removes the selected saved definition and clears its recent-file associations. **Reload** reads current settings from disk when no draft is open. If settings are unavailable, repair the file or access problem and use Reload; the editor never resets invalid data.

Canceled drafts never change settings. Save/locking/conflict failures retain the draft and show an error; retry a transient failure, or cancel and reload before reapplying an edit that conflicts with another instance. Successful catalog operations update the list immediately. Catalog edits never reread or alter the currently displayed snapshot.

The same editor is available through **Templates…** inside Open Log. Its saved changes refresh the selection choices on return without rereading the displayed log. Format detection is not yet enabled. Auto-refresh remains an independent per-tab choice.

### Supported template reading

Compile a definition once, then pass it to the parser or snapshot loader:

```csharp
LogTemplate definition = ViewerSettings.Defaults.Templates[0]; // Serilog default
CompiledLogTemplate reader = CompiledLogTemplate.Compile(definition);
LogParseResult parsed = new LogParser(reader).Parse(text);
LogSnapshot snapshot = await new LogSnapshotLoader().LoadAsync(path, reader, cancellationToken);
```

Each loaded snapshot records the exact definition actually used. Wrong template selections retain unrecognized raw content and warnings; the reader never guesses another format. The existing loader overload continues to use the Serilog Explorer layout.

Supported placeholders are case-sensitive:

| Component | Supported forms and position |
| --- | --- |
| Timestamp | `{Timestamp:yyyy/MM/dd HH:mm:ss}` or `{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz}`; first header component, after optional literal prefix. |
| Level | `{Level}` (full names) or `{Level:u3}` (`VRB`, `DBG`, `INF`, `WRN`, `ERR`, `FTL`), before Message. |
| Message | Exactly `{Message:lj}`, once, after Timestamp and Level on the first line. |
| SourceContext | `{SourceContext}`, optionally before Message. |
| Properties | `{Properties}` or `{Properties:j}`, optionally before Message; captured as rendered text. |
| TraceId / SpanId | `{TraceId}` / `{SpanId}`, optionally before Message; empty or 32/16 lowercase hexadecimal characters. |
| NewLine | `{NewLine}`, after Message; literal line endings are also supported. At least one entry line ending is required. |
| Exception | `{Exception}`, at most once, after Message and a NewLine. |

Header components require nonempty literal separators. Escaped braces (`{{` and `}}`) are literal text. Unknown placeholders, malformed braces, duplicate components other than NewLine, unsupported formats, alignment/destructuring, and multiline headers are rejected before reading or saving. No enrichment packages are loaded.

Optional fields must fit on the first line and have identifiable literal boundaries. As with the original SourceContext separator, delimiter text inside a variable-width field can be ambiguous; the reader uses the earliest boundary that completes the header. Avoid separators that occur in those values. Properties are not reconstructed into typed objects. Optional captured values are available in `LogEntry.RenderedFields` and the viewer's Entry details; raw entry text also remains available. Message includes all trailing literal text, line endings, and exception/continuation text, without guessing an exception boundary. A truncated final entry can still be read without its terminating newline.

Both seeded templates are tested using Serilog's actual formatter for all six severities, including multiline messages and exceptions. Timestamp rendering uses the template's exact format; filter bounds additionally accept optional fractions and offsets as described above.

## Reading colors

The toolbar offers **Light**, **Dark**, and **System** appearance. Light is the default, including for older settings. The choice is saved in `%LOCALAPPDATA%\SerilogExplorer\viewer-settings.json`. System follows Windows application appearance and updates on preference notifications; if the preference cannot be read, it uses Light. Mode changes retain tabs, selection, filters, ordering, and watching state. A failed save leaves the selected appearance active for this session and shows feedback; fix the settings access problem, then choose another mode to save again. Native Windows dialogs keep their OS-managed appearance.

**Formatted trace** shows the selected message with bold exception headings, emphasized application-like frames, subdued `System.`/`Microsoft.` frames, captured file/line references, and inner/async boundaries. Select text and copy normally. Frame categories use namespace heuristics, not assembly inspection. Unrecognized text stays plain; no source locations are inferred. **Entry details** retains the complete original message, and **Raw entry** retains the full original entry. Use those plain-text views when exact original line endings matter; rich-text copying can normalize paragraph/line endings.

The Level column uses bold text and the approved severity colors. Defaults are hard-coded. To override them, edit `%LOCALAPPDATA%\SerilogExplorer\appsettings.json` and restart:

```json
"Reading": {
  "colorScheme": "My scheme",
  "schemes": [
    { "name": "My scheme", "warning": "#854D0E", "fatal": "#7E22CE" }
  ]
}
```

Merge this section into the existing root object, retaining `Serilog`. Names and color roles are case-insensitive. Colors accept `#RGB` or `#RRGGBB`. Supported roles are `verbose`, `debug`, `information`, `warning`, `error`, `fatal`, `exception`, `applicationFrame`, `frameworkFrame`, and `sourceLocation`. Omitted roles keep built-in defaults; a selected scheme overrides both palette variants. Base defaults follow the active Light/Dark mode; selected scheme overrides stay unchanged across modes.

Unknown roles and invalid colors are ignored with diagnostic log warnings. Missing or ambiguous selected schemes use defaults. The application does not rewrite configuration or watch it for changes. This reading fallback does not change the existing startup requirement for valid logging configuration. There is no color settings dialog.

## Application logs

Diagnostic files are written to `%LOCALAPPDATA%\SerilogExplorer\logs\SerilogExplorer-yyyyMMdd.log`, independently of the working directory. The application loads `%LOCALAPPDATA%\SerilogExplorer\appsettings.json`; its file-sink `path` must be a file name, which startup resolves into the user log directory. The process's `LOCALAPPDATA` environment folder is used, falling back to the Windows known folder when absent. Desktop tests redirect it only in their launched child process to keep test settings and logs isolated.

Logs roll daily, permit shared file access, include source context, and flush on orderly shutdown. The configured template is:

```text
[{Timestamp:yyyy/MM/dd HH:mm:ss} {Level}] : {SourceContext} : {Message:lj} {NewLine}{Exception}{NewLine}
```

Missing or malformed configuration and log-directory setup failures produce a startup error and a nonzero exit. Serilog sink write failures after initialization follow Serilog's default best-effort behavior; they do not promise a startup error or durable delivery. Open the current diagnostic file in the viewer to dogfood the supported format. Each load writes one operation summary after taking the snapshot; Refresh displays later events. Selection and display do not log individual entries or trigger automatic reads.

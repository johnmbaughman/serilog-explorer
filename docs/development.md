# Building, testing, and working on Serilog Explorer

The application targets .NET 10 WPF on Windows. It uses CommunityToolkit.Mvvm, Material Design in XAML, and Serilog. Tests use xUnit/Moq and FlaUI.

## Build and run

Install the .NET 10 SDK with WPF build support, or Visual Studio with the .NET desktop development workload. From the repository root:

```powershell
dotnet build SerilogExplorer.slnx -c Release
dotnet run --project src/SerilogExplorer -c Release
```

To create the self-contained Windows x64 EXE, use the [publishing guide](publishing.md). It also documents the isolated local smoke check and the separate Windows Sandbox check.

Runtime configuration lives under `%LOCALAPPDATA%\SerilogExplorer`, independently of the working directory. Read the [usage guide](../README.md#settings-and-diagnostic-logs) before changing settings. Packaged defaults seed a missing user configuration; later builds do not replace an existing user copy.

## Run tests

Run these projects **sequentially** so the in-process WPF checks and real desktop tests do not compete for focus:

```powershell
dotnet test tests/SerilogExplorer.Tests -c Release
dotnet test tests/SerilogExplorer.UiTests -c Release --logger "console;verbosity=normal"
```

Both require Windows. The Core/WPF project includes an STA-thread window smoke check for bindings, layouts, selection/copy availability, theme resources, date popups, and original-text preservation. The Copy check does not change the clipboard.

FlaUI tests require an unlocked, interactive desktop. They open windows and bring them to the foreground; avoid interacting with the desktop during a run. Tests are serialized within the UI project and close only the processes they launch. Each fixture uses a temporary application copy and redirects the child process's `LOCALAPPDATA`, isolating its settings and diagnostic logs from the real user profile.

UI results and best-effort `window.png` / `automation.txt` diagnostics are under `tests/SerilogExplorer.UiTests/bin/<configuration>/net10.0-windows/artifacts/ui-tests/<scenario>-<id>/`. Failures also write `failure.txt`. Desktop capture can be obscured by other windows; direct WPF layout renders are under the Core/WPF project's output `artifacts/layout/` directory. These checks complement visual review and are not pixel-comparison tests. Generated artifacts are ignored by Git.

## Core parsing and snapshot loading

```csharp
LogTemplate definition = ViewerSettings.Defaults.Templates[0]; // Serilog default
CompiledLogTemplate reader = CompiledLogTemplate.Compile(definition);
LogParseResult parsed = new LogParser(reader).Parse(text);
LogSnapshot snapshot = await new LogSnapshotLoader().LoadAsync(path, reader, cancellationToken);
```

The parser's parameterless constructor uses the Serilog Explorer layout. The loader overload without a compiled definition uses that layout too. Each snapshot records the exact definition actually used; the parser does not infer a different format. See [supported template components](templates.md#supported-components).

Entries retain timestamp, level, source context, complete message/continuation text, raw text, and one-based inclusive source line ranges. Text before the first valid header becomes `UnrecognizedText`; malformed header-like lines remain in the content with warnings. Original whitespace and line endings are preserved. Timestamp values use timezone-unspecified wall-clock time; `TimestampText` retains the source representation and `TimestampOffset` retains an explicit offset. A valid header-shaped line inside a message starts another entry because the plain-text format is ambiguous.

The snapshot loader opens, reads, decodes, and parses off the UI thread. It opens read-only with read/write/delete sharing and reads at most the byte length captured at open. It recognizes UTF-8, UTF-16, and UTF-32 BOMs, defaulting to UTF-8 without a BOM. Decoded text excludes the BOM; byte counts include it. Invalid or incomplete encoded characters fail through `LogFileLoadException`, retaining the path and original exception. Cancellation remains `OperationCanceledException`.

Detected metadata changes produce warnings alongside retained text. Snapshot loading is best effort: same-length changes preserving metadata can evade detection, and concurrent edits can yield mixed content. A partial encoded character at the captured boundary fails decoding and can be retried after the writer finishes. The loader keeps no current-view state; each tab owns its read/cancellation lifetime and retains its previous successful snapshot on failure.

Files are held in memory, including byte/text buffers and open-tab snapshots. The viewer targets files of a few MB; it has no disk-backed large-file index. Files above the runtime byte-array limit are rejected before allocation. Auto-refresh polls metadata and rereads complete snapshots rather than incrementally tailing bytes.

## Settings and diagnostics

The settings store serializes targeted catalog/history/appearance transactions through an exclusive companion `.lock` file and atomic replacement. It rechecks current data, rejects stale template edits and detected external conflicts, and preserves invalid existing files. Programs that ignore the companion lock can still race a replacement.

Application logging loads the per-user `appsettings.json`. The configured file-sink path must be a filename; startup resolves it into the per-user `logs` directory. Logs roll daily, permit shared file access, include source context, and flush on orderly shutdown. Missing/invalid configuration or log-directory setup failures cause a startup error and nonzero exit. Sink write failures after initialization follow Serilog's best-effort behavior.

Each successful load writes an operation summary after taking its snapshot; Refresh can display those later events when reading the viewer's own log. Selecting and displaying entries does not log each entry or initiate a read.

## Decisions and implementation records

User instructions and repository conventions are in [AGENTS.md](../AGENTS.md). The plans retain design decisions, acceptance evidence, and known limits:

| Area | Record |
| --- | --- |
| Initial viewer | [Initial plan](../initial-start-plan.md) |
| Templates, editor, and history | [Template formats](../template-formats-plan.md) |
| File tabs | [Multiple tabs](../multiple-tabs-plan.md) |
| Watching and following | [Automatic refresh](../auto-refresh-plan.md) |
| Filters, ordering, and calendar | [Filtering and ordering](../filter-ordering-plan.md) |
| Colors, traces, and appearance | [Reading improvements](../reading-improvements-plan.md) |
| Per-user storage and icon | [Settings storage](../settings-storage-plan.md) |
| Usage guide and standalone delivery | [Documentation and publishing](../documentation-and-publishing-plan.md) |

Template/filter-field changes remain deferred while the user gains experience with the app. Automatic template identification/derivation is also unimplemented; do not present either as available behavior.

[Back to the usage guide](../README.md)

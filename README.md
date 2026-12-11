<img src="docs/images/serilogexplorer.png" alt="Serilog Explorer logo" width="128" />

# Serilog Explorer

Serilog Explorer helps you make sense of plain-text Serilog logs on Windows. Open a file, narrow down the entries you care about, and read the full message or exception without changing the original log.

You can compare files in separate tabs, watch a file for updates, and switch between Light, Dark, and your Windows appearance.

![Serilog Explorer showing two file tabs, colored log levels, and the selected payment error](docs/images/viewer-overview.png)

*The screenshots use fictional checkout and worker logs. File and source-code paths are examples.*

## Start here

If you have a packaged `SerilogExplorer.exe`, open it to launch the app. The Windows x64 single-file build includes its runtime; you do not need to install .NET separately. See [standalone publishing and Windows Sandbox](docs/publishing.md) to build or try that version.

To run from this repository, use Windows with the **.NET 10 SDK** and WPF build support installed. From the repository folder:

```powershell
dotnet run --project src/SerilogExplorer -c Release
```

For build and test commands, see the [developer guide](docs/development.md).

### Try a sample log

The repository includes a [checkout log](examples/checkout-demo.txt) and a [worker log](examples/worker-demo.txt). They are ordinary text files with fictional events, so you can explore the app without using your own logs.

1. Choose **Open…**, or press **Ctrl+O**.
2. Use **Browse…** to select `examples/checkout-demo.txt` from your checkout of this repository.
3. Select **Serilog Explorer** in the required **Template** dropdown.
4. Choose **Open**. You should see **12 / 12** entries with no parsing warnings.
5. Select the Error entry for order **1043**, then try **Formatted trace** or **Raw entry** below the table.

Open `examples/worker-demo.txt` the same way to try a second tab; it contains five entries.

## Open your own log

Choose a file and the template that matches how your application writes it. A template describes where the date/time, severity, message, and other fields appear. It is required; the app does not guess the format yet.

![Open Log dialog with a path, the required template choice, and recent-file controls](docs/images/open-log.png)

Two templates are included:

| Choose | When your entries start like this |
| --- | --- |
| **Serilog Explorer** | `[2026/12/10 14:04:05 Error] : Checkout.Payments : Payment failed.` |
| **Serilog default** | `2026-12-10 14:04:05.000 +00:00 [ERR] Payment failed.` |

Need a different layout? Choose **Templates…** to add or clone a definition. The [template guide](docs/templates.md) explains the editor and the formats currently supported.

A successful Open creates a new file tab. **Recent files** remembers the last 20 successful opens and their template choices; **Recent folders** helps Browse start in a familiar place. Canceling or failing to open a file does not add it to history.

If a file opens with no recognized entries, first check its template. The original content and warnings remain available for inspection.

## Read an entry

The table shows the timestamp, a bold colored level, and a one-line message preview. Select a row to read more below:

| Detail tab | What you will find |
| --- | --- |
| **Entry details** | The complete original message and exception text, source context, source line range, and any additional captured fields. |
| **Formatted trace** | The same message with recognizable exception headings, stack frames, and file/line references emphasized. |
| **Raw entry** | The complete original entry, including its header and line endings. |
| **Warnings** | Parsing and snapshot warnings for the loaded file. |
| **Unrecognized text** | Content before the first entry the selected template recognized. |

Select text and press **Ctrl+C** to copy it. The app keeps the original message and raw entry available even when you use the formatted view. Use those plain-text views when original line endings matter; copying rich text can normalize line endings.

![Dark appearance showing the formatted payment exception, inner exception, stack frames, and source locations](docs/images/formatted-trace-dark.png)

Formatted traces use conservative text recognition. `System.` and `Microsoft.` frames are subdued, other recognizable frames are emphasized, and unfamiliar text stays plain. Source locations are shown only when they are present in the log; the app does not look up missing source code.

Drag the divider between the table and details to give either area more room.

## Find the entries you need

Use the controls above the table together:

- **Levels:** tick the exact severities you want. To see Error and Fatal entries, tick both; selecting Error alone does not include Fatal.
- **Search complete entry:** enter a word or phrase. Search ignores case and includes the full raw entry, source context, and exception text. It is a literal text search, not a regular expression.
- **From / To:** set either or both date/time bounds. Leave a bound blank for no restriction on that side.

Filters combine: an entry must match the selected levels, search text, **and** date range. The status at the bottom shows matching entries out of the total, such as **2 / 12**. **Clear filters** brings all entries and levels back; it does not change the log file.

### A filtering example

With the checkout sample open:

1. Leave only **Warning** and **Error** checked.
2. Search for `payment`.
3. Set **From** to `2026/12/10 14:02` and **To** to `2026/12/10 14:04`.

You will see the slow-provider warning and the failed payment: two of the twelve entries.

![Two matching payment entries after combining severity, text, and date filters](docs/images/filter-entries.png)

### Pick a date and time

Choose the small **calendar icon at the right of From or To**. Pick a date, hour, and minute, then choose **Apply**.

<img src="docs/images/date-time-picker.png" alt="From date and time popup showing the recognized log range, a calendar, and hour and minute choices" width="330" />

The popup shows the earliest and latest timestamps recognized in the loaded log to help you choose a range. Dates outside that range are allowed. A blank From starts its draft at the earliest recognized timestamp; a blank To starts at the latest. Opening the popup does not apply a filter. **Cancel**, Escape, or clicking outside leaves the current bound unchanged; **Clear** removes it.

**From** includes the start of the chosen minute. **To** includes the whole chosen minute. For example, To `14:04` includes `14:04:59.9999999`.

You can also type bounds as `yyyy/MM/dd HH:mm` or `yyyy-MM-dd HH:mm`. Typed seconds, optional fractional seconds, and an optional signed offset are supported when you need exact bounds. Those second-level bounds stay exact rather than expanding to a whole minute. Applying a calendar selection replaces a typed bound with the chosen minute-level value. Comparison uses the clock time written in the log, without converting between time zones.

If a date is invalid or From is later than To, a message appears and the last valid filters stay applied. Correct the input or choose **Clear filters**. If no timestamps were recognized, the popup explains that; it does not prove that the source file contains no dates.

## Order the table

Click **Timestamp**, **Level**, or **Message** to sort ascending. Click the same heading again for descending, and once more to return to file order. A different column starts ascending.

Level ordering runs from Verbose through Fatal. Timestamp ordering uses the clock time written in the entry; Message ordering uses the full text, ignoring case. Equal values keep their original file order. Filters and manual Refresh retain your chosen ordering.

**Sorting or changing a filter pauses active Auto-refresh.** This keeps the view steady while you investigate.

## Keep a file up to date

Choose **Refresh** or press **F5** for a fresh snapshot of the active tab. A successful manual refresh selects its first matching entry. If the read fails, the last successful snapshot remains visible.

For ongoing updates, enable **Auto-refresh** above the table. It starts off in each new tab and checks for changes about once per second. Background tabs can keep watching independently.

- Leave **Follow newest** off to keep your selected entry and scroll position when possible.
- Turn **Follow newest** on to select and reveal the last entry as automatic updates arrive.
- Editing search, dates, levels, or ordering pauses watching in that tab. Applying a changed date from the popup pauses it too; just opening or canceling the popup does not.

**Resuming Auto-refresh resets browsing controls:** it clears search and date bounds, selects all six levels, and restores file order. Your Follow newest choice is retained.

Automatic reads keep the template definition already loaded in the tab. Saved template edits take effect with manual Refresh or a new Open. Missing, locked, or temporarily unreadable files keep their previous snapshot and can recover while watching remains enabled.

Watching follows the selected path. If rotation creates a different filename, open that file separately. This viewer checks metadata and rereads complete snapshots; it is intended for small logs of a few MB, rather than very large files. Use manual Refresh if a change was not detected.

## Work with several files

Each tab keeps its own template, filters, selected entry, detail tab, divider position, and watching choices. You can read or refresh one while another remains usable.

Hover over a file tab to see its full path and loaded template. Use its **×** button or **Ctrl+W** to close it. Closing the last tab leaves an empty workspace ready for another Open.

Opening an already-open path offers **Switch to tab**, **Open another tab**, or **Cancel**. Another tab is useful for comparing different filters; it uses the existing tab's template choice. To select a different template for that same path, close its existing tabs first and reopen it.

Open tabs and their browsing state are not restored after restart. Your recent-file history and appearance choice are remembered.

## Make it comfortable to read

Use the toolbar dropdown for **Light**, **Dark**, or **System** appearance. Light is the default, and your choice is remembered. System follows the Windows application appearance preference.

Level colors have built-in defaults for both backgrounds. You can override individual colors through a named scheme in the per-user JSON configuration; there is no color settings dialog yet. See [appearance and manual color schemes](docs/appearance.md) for the defaults and an example.

## Settings and diagnostic logs

All runtime settings live under:

```text
%LOCALAPPDATA%\SerilogExplorer
```

Paste that path into File Explorer's address bar to find them.

| File or folder | Purpose |
| --- | --- |
| `viewer-settings.json` | Saved templates, recent files/folders, and the appearance choice. |
| `appsettings.json` | Manual reading-color schemes and diagnostic logging configuration. |
| `logs\SerilogExplorer-yyyyMMdd.log` | The viewer's own daily diagnostic logs. |

On the first launch using per-user storage, legacy settings beside the executable are copied only if the corresponding per-user file is missing. Originals are retained. With no legacy configuration, the EXE supplies embedded defaults for a fresh profile. Existing per-user files always take priority, and later builds do not replace your active settings. See the [storage record](settings-storage-plan.md) for migration and rollback details.

## If something looks wrong

| What you see | What to try |
| --- | --- |
| No entries, but the file contains text | Clear filters, check the selected template, and inspect Warnings / Unrecognized text. |
| No date range in the calendar | Check whether the selected template recognized any timestamps; a different format may be needed. |
| An invalid date or reversed-range message | Correct From/To or use Clear filters. The last valid filters remain applied meanwhile. |
| Watching has paused | Check the pause message. Editing filters or ordering pauses it intentionally; resuming resets those controls. |
| A read or automatic update failed | Keep using the previous snapshot. Check that the path exists, access is allowed, and the file has valid text encoding. Retry Refresh or allow watching to recover. |
| A saved template was deleted | Close that file's existing tabs, then use Open to select a valid definition. |
| Settings are unavailable | Repair `viewer-settings.json`, then use Reload/Open. Open Log can offer explicitly chosen temporary built-in templates without replacing saved settings. |
| The app cannot start after a configuration edit | Check that `appsettings.json` is valid JSON and still contains its Serilog logging section. Startup reports the error; the app does not silently replace invalid configuration. |

Only supported plain-text Serilog layouts are recognized. The app does not currently auto-detect templates, parse structured JSON logs, or provide a disk-backed large-file view. It can read UTF-8, UTF-16, and UTF-32 with the corresponding BOMs, defaulting to UTF-8 without a BOM. Your original file is opened read-only, and other processes may continue writing to it.

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| **Ctrl+O** | Open a log. |
| **F5** | Refresh the active tab. |
| **Ctrl+W** | Close the active file tab. |
| **Ctrl+Tab** / **Ctrl+Shift+Tab** | Move to the next / previous file tab. |
| **Ctrl+C** | Copy selected text from a detail view. |

## License and acknowledgements

Serilog Explorer's original code is licensed under the [MIT License](LICENSE). Third-party code and artwork retain their own licenses and ownership.

[Serilog](https://serilog.net/) is copyright **Serilog Contributors** and is provided under the [Apache License, Version 2.0](licenses/Apache-2.0.txt). The Serilog components used here remain the work of their respective contributors; this project does not claim ownership of Serilog.

Thanks also to CommunityToolkit.Mvvm, Material Design in XAML, Microsoft.Xaml.Behaviors.Wpf, the .NET/WPF contributors, and the font and icon contributors. The [third-party notices](THIRD-PARTY-NOTICES.md) list the shipped components and link their complete license texts.

The README logo and application icon combine adapted Serilog needle-and-thread imagery with a screenshot of a Microsoft Windows folder icon. Serilog's [upstream credits](https://github.com/serilog/serilog#readme) identify **Kenneth Appiah** as the artist whose work that logo is derived from. Windows artwork remains Microsoft's. Permission for that artwork must be resolved, or the Windows-derived image replaced, before public distribution; the MIT license does not cover those underlying rights.

Serilog Explorer is an independent project. No affiliation with, sponsorship by, or endorsement from the Serilog project is claimed. Apache 2.0 does not grant general trademark rights. See [Serilog notices and attribution](SERILOG-NOTICES.md) for component details, artwork credits, and redistribution terms.

## More detail

- [Templates and supported layouts](docs/templates.md)
- [Appearance and manual color schemes](docs/appearance.md)
- [Build, test, Core API, and design records](docs/development.md)
- [Standalone publishing and Windows Sandbox](docs/publishing.md)

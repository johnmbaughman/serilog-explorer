# Working with log templates

A template tells Serilog Explorer how each log entry is laid out. **Timestamp** is when the event happened, **Level** is its severity, and **Message** is the text you want to read. The viewer needs the right template before it can separate those parts.

## Choose a starting point

Two templates are included:

| Template | Example first line |
| --- | --- |
| **Serilog Explorer** | `[2026/12/10 14:04:05 Error] : Checkout.Payments : Payment failed.` |
| **Serilog default** | `2026-12-10 14:04:05.000 +00:00 [ERR] Payment failed.` |

Both support continuation lines and exception text. The [example logs](../examples/checkout-demo.txt) use **Serilog Explorer**. If your application already has a Serilog `outputTemplate`, compare it with the definitions below.

**Serilog Explorer**:

```text
[{Timestamp:yyyy/MM/dd HH:mm:ss} {Level}] : {SourceContext} : {Message:lj} {NewLine}{Exception}{NewLine}
```

**Serilog default**:

```text
{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}
```

Literal spaces and separators matter. You can save another layout using the supported components; the viewer does not detect or derive a format automatically.

## Create or adjust a template

1. Choose **Templates…** in the main window or inside **Open Log**.
2. Select a definition. Use **Clone** to experiment with a copy, **Edit** to change it, or **Add** to start a new one.
3. Give the draft a unique name and edit **Output template**. **Insert component** inserts the selected token at the caret, replacing any selected text.
4. Check **Sample Output**. It updates as you type, using a built-in example event with a multiline message and exception. This preview does not read your log file.
5. Choose **Save draft**. If the layout is invalid or the name is already used, the explanation below the preview tells you what to fix.

![Template editor with a cloned Checkout service draft and its live sample output](images/template-editor.png)

Choose **Cancel draft** to discard unsaved changes. Closing a changed draft asks before discarding it. **Delete** removes a saved definition immediately and clears its recent-file associations. **Reload** rereads settings when no draft is open; it does not repair or replace invalid settings.

Saved edits take effect on the next **Open** or manual **Refresh**. A currently displayed log stays unchanged until a read succeeds. Auto-refresh keeps the definition already loaded in that tab, so saved template changes will not unexpectedly alter a live view.

## Supported components

Component names and formats are case-sensitive.

| Component | Supported forms and position |
| --- | --- |
| Timestamp | `{Timestamp:yyyy/MM/dd HH:mm:ss}` or `{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz}`. First header component, after an optional literal prefix. |
| Level | `{Level}` for full names or `{Level:u3}` for `VRB`, `DBG`, `INF`, `WRN`, `ERR`, `FTL`. Before Message. |
| Message | Exactly `{Message:lj}`, once, after Timestamp and Level on the first line. |
| SourceContext | `{SourceContext}`, optionally before Message. |
| Properties | `{Properties}` or `{Properties:j}`, optionally before Message. Retained as rendered text. |
| TraceId / SpanId | `{TraceId}` / `{SpanId}`, optionally before Message. Empty or 32/16 lowercase hexadecimal characters. |
| NewLine | `{NewLine}`, after Message. Literal line endings also work. At least one entry line ending is required. |
| Exception | `{Exception}`, at most once, after Message and a NewLine. |

Put nonempty literal separators between header components. Use `{{` and `}}` for literal braces. Unsupported placeholders/formats, alignment or destructuring modifiers, duplicate components other than NewLine, and multiline headers are rejected before saving or reading. Additional timestamp formats and custom filter-field mappings remain open design items.

Optional fields must fit on the first line. Avoid separators that can also occur inside those values: the reader uses the earliest boundary that completes a valid header. Properties remain text rather than reconstructed objects. Optional fields appear in **Entry details**, and **Raw entry** always retains the original text. Message includes all following exception/continuation text, without guessing a separate exception boundary.

## When the template does not match

Zero recognized entries does not necessarily mean the file is empty or has no dates. Check **Warnings** and **Unrecognized text**, then compare the file with the selected definition. To select a different template for an already-open path, close that file's tabs and open it again with the new choice.

If a saved definition is renamed, manual Refresh follows the association when available. If it is deleted, use Open to make a new explicit selection. Failed reads keep the last successful snapshot.

If `viewer-settings.json` cannot be read, Open Log offers clearly labeled **temporary built-in** templates. Pick one explicitly to keep viewing without replacing saved settings; temporary opens do not update history. Repair the settings file, use **Reload**, and reopen with a saved definition when ready. A valid but intentionally empty catalog instead needs a template created through **Templates…**.

[Back to the usage guide](../README.md)

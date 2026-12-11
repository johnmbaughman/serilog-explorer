# Appearance and reading colors

Use the toolbar dropdown to choose **Light**, **Dark**, or **System**. Light is the initial default. Your choice is remembered in `%LOCALAPPDATA%\SerilogExplorer\viewer-settings.json`.

**System** follows the Windows application appearance preference and updates when Windows reports a preference change. If the preference cannot be read, it uses Light. Changing appearance keeps your tabs, selection, filters, ordering, and watching state. Native Windows dialogs retain their OS-managed appearance.

If the choice cannot be saved, the new appearance still works for this session and a message explains the problem. Fix settings access, then choose another mode to save again.

## Default log-level colors

Level names stay visible and use bold text, so you can read the severity as well as recognize its color.

| Level | Light | Dark |
| --- | --- | --- |
| Verbose | Slate `#475569` | Slate `#94A3B8` |
| Debug | Blue `#1D4ED8` | Blue `#60A5FA` |
| Information | Green `#166534` | Green `#4ADE80` |
| Warning | Amber `#854D0E` | Amber `#FBBF24` |
| Error | Red `#B91C1C` | Red `#F87171` |
| Fatal | Purple `#7E22CE` | Purple `#C084FC` |

Formatted traces also use semantic colors for exception headings, application-like frames, framework-like frames, and captured file/line references. Unfamiliar text remains plain. The original message and full raw entry are available in their own detail tabs.

## Make a manual color scheme

There is no color settings dialog yet. To customize colors:

1. Run the app once so its per-user configuration exists.
2. Open `%LOCALAPPDATA%\SerilogExplorer\appsettings.json` in a text editor.
3. Replace only the existing **Reading** section with your scheme. Keep the **Serilog** section and the rest of the file intact.
4. Save the file and restart the app.

For example, this section overrides Warning and Fatal while retaining the other defaults:

```json
"Reading": {
  "colorScheme": "My scheme",
  "schemes": [
    {
      "name": "My scheme",
      "warning": "#B45309",
      "fatal": "#A855F7"
    }
  ]
}
```

This is a property to merge into the existing JSON object, not a replacement for the whole file. Use a comma between Reading and the neighboring properties.

Scheme names and role names are case-insensitive. Colors accept opaque `#RGB` or `#RRGGBB` hex values. Available roles are `verbose`, `debug`, `information`, `warning`, `error`, `fatal`, `exception`, `applicationFrame`, `frameworkFrame`, and `sourceLocation`.

Unspecified roles keep their hard-coded defaults, switching between the Light and Dark variants with the active appearance. Your explicit overrides stay the same across both modes, so check them against both backgrounds if you use both. Configuration is read at startup; editing the file does not change an already-running app.

Unknown roles and invalid colors are ignored with diagnostic log warnings. A missing or ambiguous selected scheme uses defaults. A malformed `appsettings.json` still prevents startup because it also contains the required logging configuration; the app does not rewrite it for you.

This follows the named `schemes` / `colorScheme` approach used by [Windows Terminal](https://learn.microsoft.com/en-us/windows/terminal/custom-terminal-gallery/custom-schemes), with log-specific roles rather than ANSI color slots.

[Back to the usage guide](../README.md)

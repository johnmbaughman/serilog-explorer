# Reading improvements

## Agreed direction

- Identify the six Serilog levels by color. Only the Level column's text is bold and colored; retain the written severity names.
- Color defaults are hard-coded. Manual theme configuration overrides them, using Windows Terminal's named `schemes` plus `colorScheme` selection pattern as the reference. No settings dialog for this slice. Unspecified colors retain their defaults.
- All supporting text must use the active mode's foreground colors too: table headers, configuration/hex values, raw/original traces, labels, and action text. Do not leave inherited light-mode black text on dark backgrounds. Semantic level/frame colors remain distinct from ordinary readable foreground text.
- Approved light-theme defaults: Verbose `#475569` (slate), Debug `#1D4ED8` (blue), Information `#166534` (green), Warning `#854D0E` (amber), Error `#B91C1C` (red), Fatal `#7E22CE` (purple).
- Approved dark counterparts for the separately queued theme-mode work: `#94A3B8`, `#60A5FA`, `#4ADE80`, `#FBBF24`, `#F87171`, `#C084FC`, in the same level order. This does not implement application appearance modes.
- The user selected **Formatted trace**, with the **original trace definitely still available**. Preserve original text and copyable content; distinguish exception headings, application frames, framework frames, file/line references, and inner exceptions without discarding source content. The structured frame explorer is not selected for this slice.

Reference: [Windows Terminal custom schemes](https://learn.microsoft.com/en-us/windows/terminal/custom-terminal-gallery/custom-schemes). This adopts the configuration pattern for semantic log-level colors; it does not interpret log levels as Terminal ANSI colors.

## Proposed configuration shape

An optional `Reading` section in `appsettings.json` selects a named scheme. A chosen scheme supplies only the level overrides the user wants:

```json
{
  "Reading": {
    "colorScheme": "My scheme",
    "schemes": [
      {
        "name": "My scheme",
        "warning": "#854D0E",
        "fatal": "#7E22CE"
      }
    ]
  }
}
```

The precise loading, validation/error fallback, reload timing, and interaction with future Light/Dark/System modes must be settled in the implementation plan. No application implementation stage is marked complete by this design preview.

## Design evidence

The light defaults were numerically checked against white, the current light application background, and a representative `#D9D9D9` selected-row background. Against that selected-row gray, ratios range from 4.58:1 to 5.37:1. This is a palette calculation, not a full accessibility audit or a guarantee for user overrides/different selection themes.

An illustrative in-chat comparison is under ignored `artifacts/design/log-reading-scheme.html`. It contains sample exception data, not captured application errors or an implemented product screen.

After the user approved the light palette and formatted trace, a dark-first preview was added at ignored `artifacts/design/log-reading-dark-preview.html`. Explicit Light/Dark buttons change only the chat preview. The original trace remains available through an unchanged-text disclosure. The user subsequently approved the dark preview and confirmed these discussions establish decisions/context for implementation. Supporting text colors were corrected in the preview and must follow the selected mode in the application. Both palettes and the formatted-trace direction are now approved; application implementation has not started.

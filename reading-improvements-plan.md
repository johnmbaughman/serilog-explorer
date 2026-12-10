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

## Implementation stages

Implementation authorized after the design decisions were recorded. Work through tested local stages; do not push. The daily usage balance is not exposed to the agent, so no quota-exhaustion claim can be made.

### Stage 20 — Manual schemes and bold levels

**Complete.** Release Core/WPF suite: 306 passing tests, including 13 new configuration cases and actual bold/colored WPF text with dynamic palette replacement. Style-enforcer checked all 72 C# files; factory-return `var` declarations were made explicit. Remaining reports reflect the previously documented apparent-type/initializer/multiline-expression limitations. Whitespace formatting and diff checks were run. Desktop acceptance remains Stage 22.

Read optional `Reading` configuration once at startup. Select a named scheme case-insensitively; absent settings use hard-coded defaults. Overlay only known, valid `#RGB`/`#RRGGBB` role values. Missing roles keep defaults; invalid values, unknown selected names, duplicate selected names, or unreadable reading settings retain usable defaults and report warnings. The active scheme overrides semantic severity roles and trace presentation roles, not Terminal ANSI slots. No settings dialog, settings-store migration, file rewrite, or live file reload. Apply frozen WPF resources and bold colored Level text, preserving typed sorting and row selection. Verify successful/failure configuration cases and actual WPF styling; commit.

### Stage 21 — Formatted trace with preserved originals

**Implemented.** A separate selectable Formatted trace tab preserves Entry details and Raw entry. Seven new classification tests cover mixed line endings, Unicode, nested/async boundaries, captured source locations and malformed/unfamiliar text. WPF verifies original strings, semantic runs, selection clearing/restoration and minimum layout. A real-process desktop test initially exposed stale UI Automation text after replacing the rich document; retaining its text container fixes row-selection updates, and the scenario now passes. Framework/application categories are namespace heuristics, not assembly provenance. Rich-text copying may normalize line endings; original plain-text views remain available. Style-enforcer checked all 77 C# files, with known apparent-type/initializer/multiline-expression limitations. Full acceptance follows in Stage 22.

Add a read-only selectable formatted trace view while keeping the complete original message and Raw entry available. Classify recognizable .NET exception headings, stack frames, file/line references, inner-exception markers and async boundaries conservatively; leave unfamiliar text readable and unchanged. Formatting is presentation only: do not mutate entries, infer missing source, reorder source lines, or change template parsing/filtering. Use theme-aware role brushes. Verify ordinary text, nested/async traces, malformed text, exact copy/original preservation, selection changes, minimum layout, and desktop flows; commit.

### Stage 22 — Reading acceptance

Run Release build and sequential full Core/WPF and desktop gates, review styles and layout artifacts, document manual configuration and formatting limits, and commit. Continue to the queued appearance-mode work after this slice while usage remains available. Field mapping and template derivation require their own scoped plans.

### Next — Light / Dark / System appearance

Use the approved paired palettes and theme-aware foregrounds across all supporting text. Specify and test the manual mode selector, system-mode detection/updates, and interaction with selected scheme overrides before committing implementation. No color-settings dialog.

## Design evidence

The light defaults were numerically checked against white, the current light application background, and a representative `#D9D9D9` selected-row background. Against that selected-row gray, ratios range from 4.58:1 to 5.37:1. This is a palette calculation, not a full accessibility audit or a guarantee for user overrides/different selection themes.

An illustrative in-chat comparison is under ignored `artifacts/design/log-reading-scheme.html`. It contains sample exception data, not captured application errors or an implemented product screen.

After the user approved the light palette and formatted trace, a dark-first preview was added at ignored `artifacts/design/log-reading-dark-preview.html`. Explicit Light/Dark buttons change only the chat preview. The original trace remains available through an unchanged-text disclosure. The user subsequently approved the dark preview and confirmed these discussions establish decisions/context for implementation. Supporting text colors were corrected in the preview and must follow the selected mode in the application. Both palettes and the formatted-trace direction are approved. Manual schemes and Level presentation are implemented in Stage 20; trace formatting and appearance modes follow.

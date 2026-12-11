# Reading improvements

## Agreed direction

- Identify the six Serilog levels by color. Only the Level column's text is bold and colored; retain the written severity names.
- Color defaults are hard-coded. Manual theme configuration overrides them, using Windows Terminal's named `schemes` plus `colorScheme` selection pattern as the reference. No settings dialog for this slice. Unspecified colors retain their defaults.
- All supporting text must use the active mode's foreground colors too: table headers, configuration/hex values, raw/original traces, labels, and action text. Do not leave inherited light-mode black text on dark backgrounds. Semantic level/frame colors remain distinct from ordinary readable foreground text.
- Approved light-theme defaults: Verbose `#475569` (slate), Debug `#1D4ED8` (blue), Information `#166534` (green), Warning `#854D0E` (amber), Error `#B91C1C` (red), Fatal `#7E22CE` (purple).
- Approved Dark defaults, applied by Stage 24: `#94A3B8`, `#60A5FA`, `#4ADE80`, `#FBBF24`, `#F87171`, `#C084FC`, in the same level order. Appearance implementation and acceptance are recorded in Stages 24–25.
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

**Complete.** Release solution build: zero warnings/errors. Full sequential acceptance: **313 Core/WPF + 37 desktop = 350 passing tests**, with no skipped tests (`artifacts/acceptance/2026-12-09-stage22/Core.trx` and `UI.trx`). The desktop suite completed in 5m27s. Direct WPF renders verify the formatted view at minimum size; compact detail headers keep all five tabs within the window. Repository whitespace verification and diff checks pass. Style-enforcer checked all 77 C# files in Stage 21 and the final touched files were rechecked; one remaining factory-return builder declaration was made explicit during acceptance. Remaining tool reports match the documented apparent-type/initializer/multiline limitations. Manual schemes and formatting limits are documented in README. Settings storage moves in Stage 23; appearance follows in Stages 24–25.

Run Release build and sequential full Core/WPF and desktop gates, review styles and layout artifacts, document manual configuration and formatting limits, and commit. Continue to the queued appearance-mode work after this slice while usage remains available. Field mapping and template derivation require their own scoped plans.

### Next — Light / Dark / System appearance

Use the approved paired palettes and theme-aware foregrounds across all supporting text. Specify and test the manual mode selector, system-mode detection/updates, and interaction with selected scheme overrides before committing implementation. No color-settings dialog.

The user chose **Light by default, with a remembered toolbar choice**. Existing settings without an appearance field must keep Light. Add a targeted transaction to the existing viewer-settings store so changes preserve concurrent catalog/history edits. Failed saves keep the current session usable and show that the choice was not saved; do not overwrite invalid settings.

The subsequent user request moves all runtime settings to LocalAppData first, as Stage 23 in [settings-storage-plan.md](settings-storage-plan.md). The appearance choice will be stored at that new location.

Stage 24 implements and verifies Light/Dark selection, persistence, and all client-area foreground/background resources, including date popups and original/trace text. System uses the installed MaterialDesignThemes 5.4.0 system-theme lookup with a Light fallback, updates on Windows preference notifications, and releases subscriptions at shutdown. Notifications are marshaled to the WPF dispatcher; explicit Light/Dark ignore OS changes. Resolve the already captured reading overrides over each base palette without rereading configuration. No Fluent-theme migration or new packages.

**Stage 24 implemented.** Light remains the initial/default mode, and toolbar choices save through a targeted catalog/history-preserving transaction. Failure feedback keeps the current session choice and preserves invalid/locked settings. Fourteen new Core cases cover older-file compatibility, palette resolution/fallback, System notification behavior, preservation across catalog/history transactions, invalid modes and save recovery. The full Core/WPF suite passes 335 tests. The WPF smoke test verifies minimum layout, readable original/raw/trace text, dark template samples, calendar popup, and captured overrides across both palettes. Dark uses lighter Indigo/Teal accents for readable selected tabs and actions. Two focused desktop tests verify Dark/System restarts, uninterrupted watching and filters, and locked-save recovery. Initial automation selections left dropdown popups open, consuming the window-close command; explicitly collapsing them fixes the tests. Style-enforcer covered all 86 C# files; remaining findings match the established apparent-type/initializer/multiline limitations. Final full acceptance follows in Stage 25. Windows notification routing/subscription lifecycle is implemented; changing the real OS preference interactively has not been exercised.

Appearance is an optional added JSON property; existing files keep Light without a rewrite. Original installation-side files remain available for older binaries. If manually transferring a new settings copy back to a pre-appearance build, remove its `appearance` property from that backup copy first; older strict readers reject unknown properties. No automatic downgrade or synchronization is performed.

Final visual checks also correct mode-aware foregrounds for calendar/close glyphs. The selected-row fill uses `#202020` in Dark and `#D9D9D9` in Light so it does not wash out semantic level colors. WPF verifies all six default severity brushes against the actual selected-row background at a minimum 4.5:1 computed contrast, using the [W3C contrast calculation](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html). This is a focused default-palette check, not a complete accessibility audit or a guarantee for manual overrides.

Stage 25 runs full sequential Core/WPF and desktop acceptance, reviews Light/Dark minimum-layout artifacts, dialogs and date popup, updates usage documentation, and commits. Verify old settings load without rewriting, mode survives catalog/history transactions and restart, failure cases preserve settings, and selection/filter/watch state survives mode changes. Native Windows dialogs keep their OS-managed appearance. Do not implement template field mapping or derivation during this appearance slice.

**Stage 25 complete.** Release solution build: zero warnings/errors. Full sequential acceptance: **335 Core/WPF + 40 desktop = 375 passing tests**, with no skips (`artifacts/acceptance/2026-12-10-stage25/Core.trx` and `UI.trx`). The desktop suite completed in 6m06s. Reviewed direct WPF renders for Light/Dark minimum layouts, formatted trace, template editor and calendar popup. All six default severity colors pass the actual selected-row contrast check in both modes. Style-enforcer checked all 86 C# files in Stage 24 and final touched files were rechecked; repository whitespace verification and diff checks pass. README covers current behavior and per-user paths. Real OS preference changes were not driven interactively; deterministic policy/notification handling, actual System startup/restarts and process shutdown were exercised.

## Deferred template/filter-field work

The user explicitly left this item open until they have run the app long enough to understand what is needed. Do not implement role-display changes, additional timestamp formats, or custom field mappings based on the earlier alternatives. Revisit scope using their experience and examples when they are ready; no answer is currently required.

The reader already recognizes named `Timestamp` and `Level` roles. Its timestamp formats are currently limited to `yyyy/MM/dd HH:mm:ss` and `yyyy-MM-dd HH:mm:ss.fff zzz`. No additional field mapping or automatic derivation is implemented in this slice.

## Design evidence

The light defaults were numerically checked against white, the current light application background, and a representative `#D9D9D9` selected-row background. Against that selected-row gray, ratios range from 4.58:1 to 5.37:1. This is a palette calculation, not a full accessibility audit or a guarantee for user overrides/different selection themes.

An illustrative in-chat comparison is under ignored `artifacts/design/log-reading-scheme.html`. It contains sample exception data, not captured application errors or an implemented product screen.

After the user approved the light palette and formatted trace, a dark-first preview was added at ignored `artifacts/design/log-reading-dark-preview.html`. Explicit Light/Dark buttons change only the chat preview. The original trace remains available through an unchanged-text disclosure. The user subsequently approved the dark preview and confirmed these discussions establish decisions/context for implementation. Supporting text colors were corrected in the preview and must follow the selected mode in the application. Both palettes and the formatted-trace direction are approved. Manual schemes, trace formatting, and appearance are implemented in Stages 20–24; Stage 25 records final acceptance.

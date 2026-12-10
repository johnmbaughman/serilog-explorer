# Date filters, column ordering, and watching

Authorized 2026-12-09 after automatic-refresh acceptance (`17f7262`: 260 Core/WPF and 33 desktop cases). Commit completed stages locally; do not push.

## Behavior

- All state belongs to one tab. Changing search, either timestamp bound (including invalid edits), a severity checkbox, clearing filters, or choosing a column ordering pauses that tab's active watching and cancels its automatic read. Retain the snapshot and explain why watching paused. Other tabs remain independent.
- Enabling/resuming Auto-refresh clears every filter: search, both bounds/calendar selections, validation and last-valid predicates, and **all six log levels return to selected**. Restore source-file order. Keep the separate Follow newest choice; its existing selection behavior then applies.
- Header clicks cycle ascending, descending, then source-file order. Changing columns starts ascending. Compare parsed wall-clock timestamps, numeric Serilog severity, and case-insensitive ordinal complete message text. Equal keys keep source-file order. Sorting preserves a visible selected entry. Manual Refresh retains filters and chosen ordering; resuming watching resets both.
- Date picker presentation/range decisions are awaiting the user's answers. Preserve exact inclusive bounds, fractions/offsets, and last-valid-filter behavior. Calendars must correlate with the loaded entries rather than the computer's current date. Empty/unrecognized files must remain usable.
- No new dependencies, persistent filter/sort/watch preferences, multi-column sorting, timezone conversion, large-file indexing, or unrelated template changes.

## Stages

### Stage 17 — Pause/resume and column ordering

Add per-tab pause feedback, cancel/suppress reads on filter/sort edits, reset all controls/levels/order on watch enable, typed stable sorting and header glyphs. Update affected existing auto-refresh assertions to the new explicit contract and add success/failure/race/tab-independence tests. Verify Core/WPF and focused desktop workflows, review all repository C# style, update usage, and commit.

**Completed.** Filter control edits (including invalid input), severity changes, Clear filters, and header ordering pause active watching and cancel its automatic operation. Resume resets search/bounds, validation and last-valid predicates, all six severities, and source-file ordering. Stable parsed timestamp/numeric-level/ordinal-message sorting is owned by the tab and survives filtering/manual Refresh. WPF header clicks use the tab's three-state cycle and matching glyphs; resume clears glyphs. Selection and other tabs remain independent. README describes current behavior.

Release Core/WPF build reported no warnings/errors. All **272 Core/WPF tests passed** (`artifacts/acceptance/2026-12-09-stage17/Core-accepted.trx`). The real desktop header-cycle/pause/resume workflow passed (`Ordering-UI-accepted.trx`), proving all levels restored, invalid bounds cleared, source order restored, and automatic updates resumed. Tests include invalid sort keys, empty/disposed state, filter-driven cancellation with ignored-token late results after immediate resume, per-tab independence, stable ties, manual refresh, and WPF glyph reset. Initial new collection assertions accidentally compared immutable-array storage identity; changed to explicit entry sequence assertions. The first desktop sequence also set invalid input before a level edit, correctly retaining the previous valid predicate; reordered the scenario to establish the intended valid predicate before testing its invalid-state reset.

StyleEnforcer checked all **61 repository C# files**, with ReSharper skipped, under ignored `artifacts/style/stage17/`. New sorting implementations have no findings; remaining findings match established apparent-type `var`, compact-block/initializer, and multiline-spacing limitations. .NET whitespace verification and Git whitespace checks pass. Generated files were not edited. Stage 18 remains paused on the calendar presentation/range decisions; Stage 19 supplies the final combined desktop regression gate.

The additional complete Stage 17 desktop regression gate passed all **34 scenarios**, with no failures or skips (`artifacts/acceptance/2026-12-09-stage17/Regression.trx`): **306 distinct passing tests** with Core/WPF. Existing template/editor/history, reading/failure/recovery, keyboard/minimum layout, multi-tab, and automatic-update scenarios remain passing after the new browsing contract. The calendar portion remains unimplemented pending the user's two presentation/range choices.

### Stage 18 — Log-aware date pickers

After the calendar decisions are settled, add native WPF date pickers and log-range guidance, preserve exact timestamp editing and synchronization without spurious watch pauses during reads, and handle clearing/invalid/reversed/out-of-range/empty cases. Verify exact filter semantics, per-tab ranges, keyboard/minimum layout and desktop workflows; update usage and commit.

### Stage 19 — Acceptance

Run Release build, sequential full Core/WPF and desktop gates, inspect direct WPF/desktop artifacts, record requirement evidence and limits, and commit. Stop after this agreed filter/date-picker/sorting slice.

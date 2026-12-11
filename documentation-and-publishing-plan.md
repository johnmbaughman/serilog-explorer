# Documentation and single-file publishing

## Stage 26 — Friendly usage guide

**Complete.** README now walks through actual usage in a friendly tone, with six inspected real WPF screenshots and two fictional example logs. Linked template, appearance and developer guides retain the detailed reference material; historical acceptance stays in the existing plans. The capture verified 12 checkout entries, 5 worker entries, zero parser warnings, and exactly two matches for the documented filter. All 31 local links/image paths across the five usage/reference Markdown files were checked. Repository style-enforcer checked all 86 C# files, with the established apparent-type/initializer/multiline limitations; the ignored capture helper was checked separately. Diff whitespace checks pass. Production C# behavior was not changed for this documentation stage. The first capture harness accidentally permitted normal App startup and read the saved appearance; it was replaced with a fixture-only Application using the production resource dictionary, and all committed screenshots were regenerated with isolated settings.

Replace the implementation-history-heavy README with a task-oriented guide: start the app, try the included fictional logs, choose a template, inspect/copy entries and formatted/original traces, combine date/text/level filters, sort columns, use independent tabs, watch/follow, switch appearance, and find settings/logs. Include real UI captures with no private data. Keep API details, test procedures, template reference and detailed color configuration in linked documentation; implementation evidence stays in established plans. Do not implement the deferred template/filter-field work.

Verify the sample logs through the existing parser and reproduce the documented filtering example. Inspect all screenshots, check Markdown links/image paths, and commit documentation locally before publishing work.

## Stage 27 — Self-contained single-file Windows application

The user requested a self-contained single-file application after the documentation update and will test it in Windows Sandbox. Target Windows x64, provide a reproducible publish profile/command, and produce one executable with its .NET/WPF runtime and native dependencies. Per-user configuration still belongs under LocalAppData. Seed missing configuration from an embedded default when no installation-side legacy configuration exists, preserving existing user settings and legacy migration.

Verify build/runtime-bundle contents, actual startup from a folder containing only the EXE, new-profile configuration seeding, and existing-profile preservation. Run relevant failure/regression tests and repository C# style checks. Provide the output path, checksum and short Sandbox instructions; report local verification separately from the user's clean Sandbox test. Do not upload, push, sign, or create an installer.

The documentation capture restore surfaced NU1903 for transitive System.Text.Json 11.0.0. Verify the upstream advisory and smallest patched dependency/runtime versions before final packaging; do not suppress the advisory or knowingly package an affected runtime. Record exact version changes and validation in the publishing results.

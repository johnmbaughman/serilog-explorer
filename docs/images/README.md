# Usage-guide screenshots

The supplied replacement `serilogexplorer.png` README illustration and application icon now use a blue folder, log document, magnifier, and silver sewing needle, without the earlier red thread or spool. The author described ChatGPT generation with the Serilog logo as a reference and a text description of a folder, followed by iterations toward a more distinct design. This replaces the earlier Windows-screenshot composition. See [Serilog attribution](../../SERILOG-NOTICES.md) and [third-party notices](../../THIRD-PARTY-NOTICES.md) for provenance and applicable artwork rights; the replacement is not a claim of legal clearance.

These are captures of the application's real WPF views, using the fictional [checkout](../../examples/checkout-demo.txt) and [worker](../../examples/worker-demo.txt) logs. The final captures use isolated fixture settings and the production resource dictionary. They show the client area without operating-system window chrome. Displayed `C:\Logs` and `C:\Demo` paths are illustrative; no personal logs or private paths are included.

| Image | State to reproduce |
| --- | --- |
| `viewer-overview.png` | Light mode; open both examples with Serilog Explorer; select the checkout payment error and Entry details. |
| `open-log.png` | Open Log with the checkout path and Serilog Explorer selected; history contains both example paths. |
| `filter-entries.png` | Checkout; only Warning and Error checked; search `payment`; From `2026/12/10 14:02`; To `2026/12/10 14:04`; select the error. Two of twelve entries match. |
| `date-time-picker.png` | Open the From calendar from that filtered view. |
| `formatted-trace-dark.png` | Clear filters; select the payment error; open Formatted trace; choose Dark. |
| `template-editor.png` | Light mode; clone Serilog Explorer, name the unsaved draft Checkout service, and leave its live sample visible. |

When refreshing screenshots, keep sample data and theme/selection state consistent with the surrounding guide. Inspect every image for readability and accidental personal paths. The local capture helper under ignored `artifacts/readme-capture/` also validates the examples (12 checkout entries, 5 worker entries, zero parse warnings) and the documented two-entry filter. It is a documentation aid, not a production feature or a replacement for application tests.

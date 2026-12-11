# Serilog notices and attribution

This document covers the Serilog components and Serilog-referenced imagery used by Serilog Explorer. See [third-party notices](THIRD-PARTY-NOTICES.md) for the complete shipped dependency inventory, other licenses, and replacement-artwork provenance.

## Project and upstream ownership

The [MIT License](LICENSE) in this repository applies to Serilog Explorer's original code. It does not relicense Serilog, transfer ownership of upstream work, or grant rights to third-party names or artwork beyond their applicable terms.

Serilog is copyright **Serilog Contributors**. Serilog and its related packages remain the work of their respective upstream contributors. Serilog Explorer is an independent application that uses Serilog; no affiliation, sponsorship, or endorsement by the Serilog project is claimed.

## Serilog components used here

The installed packages identify their license as **Apache-2.0** and their author as **Serilog Contributors**:

| Component | Version | Upstream project |
| --- | --- | --- |
| Serilog | 4.4.1 | [serilog/serilog](https://github.com/serilog/serilog) |
| Serilog.Settings.Configuration | 11.0.0 | [serilog/serilog-settings-configuration](https://github.com/serilog/serilog-settings-configuration) |
| Serilog.Sinks.File | 7.0.0 | [serilog/serilog-sinks-file](https://github.com/serilog/serilog-sinks-file) |

Retained upstream notices:

- **Serilog:** Copyright © Serilog Contributors, as recorded in its package metadata and README.
- **Serilog.Sinks.File:** Copyright © 2016 Serilog Contributors, as recorded in its package README.

The complete, unmodified [Apache License, Version 2.0](licenses/Apache-2.0.txt) is included in this repository. The canonical text is available from the [Apache Software Foundation](https://www.apache.org/licenses/LICENSE-2.0.txt).

## Name, logo, and artwork

The **Serilog** name and upstream logo identify the supported logging project. Rights in those names, marks, and original artwork remain with their respective rights holders. Section 6 of Apache 2.0 does not grant general permission to use upstream trade names or trademarks; attribution here does not claim such a grant or imply endorsement.

Serilog's [official README](https://github.com/serilog/serilog#readme), also included in the Serilog 4.4.1 package, credits its needle-and-thread logo as a derivative of work by **[Kenneth Appiah](https://www.kensets.com/)**.

The application icon (`src/icon/serilogexplorer.ico`) depicts a blue folder, log document, magnifier, and silver sewing needle. The README logo (`docs/images/serilogexplorer.png`) is a later supplied revision featuring a blue folder, document, magnifier, and `.log` label; it contains no needle or thread. The author described ChatGPT generation using the Serilog logo as an initial reference, followed by iterations to distinguish the design. The folder was requested in text rather than supplied as a Windows screenshot for that generation. These replace the earlier screenshot-based composition. The reference history is retained without asserting that shared subject matter alone makes the current image a derivative of protected artwork. The project's MIT license does not by itself grant additional rights in any underlying upstream artwork or branding.

## Redistribution

When redistributing these Serilog components, include a copy of Apache 2.0, preserve the applicable upstream copyright and attribution notices, identify modifications to upstream files, and retain any applicable upstream NOTICE material supplied with the work. Section 4 of the included license contains the full conditions. A single-file executable does not remove these obligations; provide the applicable license and notices with its distribution.

These Serilog-related notices supplement the upstream terms; the included license text governs use of the covered components. Other dependencies retain their own terms.

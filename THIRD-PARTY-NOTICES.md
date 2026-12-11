# Third-party notices

Thank you to the projects and contributors that make Serilog Explorer possible.

Serilog Explorer's original code is covered by [its MIT license](LICENSE). Third-party code, fonts, icons, and artwork retain their own copyrights and licenses. No upstream ownership, affiliation, sponsorship, or endorsement is claimed.

## Included libraries and runtimes

This inventory matches the Windows x64 self-contained build inspected on 2026-12-10. It includes transitive runtime dependencies, not just direct package references. Versions must be reviewed when dependencies or runtime packs change.

| Component | Version | License and retained notices |
| --- | --- | --- |
| CommunityToolkit.Mvvm | 8.4.2 | [MIT](licenses/CommunityToolkit-MIT.txt); [upstream notices](licenses/CommunityToolkit-ThirdPartyNotices.txt) |
| MaterialDesignColors, MaterialDesignThemes | 5.4.0 | [MIT](licenses/MaterialDesignInXaml-MIT.txt); see fonts and icons below |
| Microsoft.Extensions.Configuration | 11.0.0 | Microsoft group A below |
| Microsoft.Extensions.Configuration.Abstractions | 11.0.0 | Microsoft group A |
| Microsoft.Extensions.Configuration.Binder | 11.0.0 | Microsoft group A |
| Microsoft.Extensions.Configuration.FileExtensions | 11.0.0 | Microsoft group A |
| Microsoft.Extensions.Configuration.Json | 11.0.0 | Microsoft group A |
| Microsoft.Extensions.DependencyModel | 11.0.0 | Microsoft group A |
| Microsoft.Extensions.FileProviders.Abstractions | 11.0.0 | Microsoft group A |
| Microsoft.Extensions.FileProviders.Physical | 11.0.0 | Microsoft group A |
| Microsoft.Extensions.FileSystemGlobbing | 11.0.0 | Microsoft group A |
| Microsoft.Extensions.Primitives | 11.0.0 | Microsoft group A |
| Microsoft.Xaml.Behaviors.Wpf | 1.1.142 | [MIT](licenses/XamlBehaviors-MIT.txt) |
| Serilog | 4.4.1 | [Apache 2.0](licenses/Apache-2.0.txt); [Serilog notices](SERILOG-NOTICES.md) |
| Serilog.Settings.Configuration | 11.0.0 | Apache 2.0; Serilog notices |
| Serilog.Sinks.File | 7.0.0 | Apache 2.0; Serilog notices |
| System.IO.Pipelines | 11.0.1 | Microsoft group B below |
| System.Text.Encodings.Web | 11.0.1 | Microsoft group B |
| System.Text.Json | 11.0.1 | Microsoft group B |
| Microsoft.NETCore.App.Runtime.win-x64 | 10.0.16 | [MIT](licenses/DotNet-Runtime-MIT.txt); [runtime notices](licenses/DotNet-Runtime-ThirdPartyNotices.txt) |
| Microsoft.WindowsDesktop.App.Runtime.win-x64 | 10.0.16 | [MIT](licenses/WindowsDesktop-Runtime-MIT.txt); [WPF notices](licenses/Wpf-ThirdPartyNotices.txt); [Windows Forms notices](licenses/WinForms-ThirdPartyNotices.txt) |

**Microsoft group A:** [MIT](licenses/Microsoft-DotNet-MIT.txt), with the [11.0.0 package notices](licenses/Microsoft-Notices-E3A241A6CF35.txt). **Microsoft group B:** the same MIT license, with the [11.0.1 package notices](licenses/Microsoft-Notices-51FE2CC0347F.txt). Each group shares byte-identical notices in its installed packages; one unmodified copy is retained per group.

Retained package copyright statements include:

- CommunityToolkit.Mvvm: `(c) .NET Foundation and Contributors. All rights reserved.`
- MaterialDesignColors and MaterialDesignThemes: `Copyright 2026 James Willock/Mulholland Software Ltd`. Their MIT license also credits James Willock, Mulholland Software and Contributors.
- Microsoft.Extensions.*, Microsoft.Xaml.Behaviors.Wpf, and System.* packages listed above: `© Microsoft Corporation. All rights reserved.` Their complete upstream license texts contain additional copyright statements.
- Serilog: `Copyright © Serilog Contributors`; Serilog.Sinks.File: `Copyright © 2016 Serilog Contributors`.

The complete notices are retained even where an upstream repository-wide notice covers components outside this application's execution paths. Their inclusion does not mean every named component is used by this app.

## Fonts and interface icons

MaterialDesignThemes.Wpf 5.4.0 embeds 18 Roboto/Roboto Condensed font resources. The bundled font metadata identifies the [Apache License, Version 2.0](licenses/Apache-2.0.txt) and credits Google. The regular Roboto face states `Copyright 2011 Google Inc. All Rights Reserved.` These fonts retain their own copyright and license; the toolkit's MIT license does not replace them.

The toolkit also supplies the [Material Design Icons](https://github.com/Templarian/MaterialDesign) collection from Pictogrammers and its contributors. Retain the [upstream icon license](licenses/MaterialDesignIcons-LICENSE.txt) and [Apache 2.0](licenses/Apache-2.0.txt). The upstream notice distinguishes icon/font licensing from its MIT-licensed supporting code. Material Design Icons is separate from the application's supplied logo.

## Application logo and artwork

The application icon (`src/icon/serilogexplorer.ico`), supplied by the project author on 2026-12-10, depicts a blue folder, log document, magnifier, and silver sewing needle. The current README logo (`docs/images/serilogexplorer.png`) is the later supplied `Glossy Blue Log File Search Icon.png`, depicting a blue folder, document, magnifier, and `.log` label without a needle or thread. The author described generating the earlier artwork with ChatGPT using the Serilog logo as a reference and a text request for a folder reminiscent of Windows Explorer or macOS Finder, then iterating toward a more distinct design. These replace the earlier composition that used a Windows folder screenshot; that screenshot is not the stated source of the replacement folder illustration. Retaining the generation history does not assert that a common logging theme or generic objects alone incorporate protected Serilog artwork.

The supplied reference and generation history do not establish independent authorship or grant rights to underlying reference artwork. Serilog's upstream credit identifies Kenneth Appiah as the artist whose work its logo derives from; see [the detailed Serilog attribution](SERILOG-NOTICES.md). Retain that provenance without claiming that visual differences establish legal clearance. The project's MIT license does not grant additional rights in upstream artwork or branding. **Confirm the applicable reference-artwork permissions before public distribution.** No Microsoft or Apple artwork license is claimed from a text request for a generic folder.

The usage-guide screenshots show this application's views with fictional sample logs. Their embedded controls, fonts, and interface icons remain subject to the notices above.

## Development tools and design references

The test projects use xUnit 2.9.3, xunit.runner.visualstudio 3.1.4, Microsoft.NET.Test.Sdk 17.14.1, coverlet.collector 6.0.4, Moq 4.21.0, and FlaUI.UIA3 5.0.0. These and their test-only dependencies are development tools, absent from the application's published dependency manifest. They retain their upstream licenses; this inventory does not relicense them or describe a distribution of their binaries. The externally installed StyleEnforcer is likewise a development tool, not bundled with the app.

[TailBlazer](https://github.com/RolandPheasant/TailBlazer) was a file-watching design reference. No TailBlazer or DynamicData package is included in the published application, and no copied TailBlazer implementation has been identified in the source review.

## Redistribution and maintenance

Distribute `LICENSE`, `THIRD-PARTY-NOTICES.md`, `SERILOG-NOTICES.md`, and the complete `licenses/` directory with the executable. A single-file application still needs its accompanying legal materials. Review the artwork issue above before public distribution.

The full upstream license texts govern their covered components. Preserve applicable notices and copyright statements, and mark any modifications to upstream work as required by those licenses. [License provenance](licenses/README.md) records where the retained texts came from. Recheck this inventory against the actual published `.deps.json` and assets after dependency, runtime, font, or artwork changes.

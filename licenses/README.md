# License text provenance

These files retain upstream text without editing. Serilog Explorer's own license is [../LICENSE](../LICENSE). This directory supplements [the component inventory](../THIRD-PARTY-NOTICES.md), including its artwork permission issue.

| Retained file | Source |
| --- | --- |
| [Apache-2.0.txt](Apache-2.0.txt) | [Apache Software Foundation canonical license](https://www.apache.org/licenses/LICENSE-2.0.txt); applies to the Serilog packages and bundled Roboto fonts, and accompanies the icon collection notice |
| [CommunityToolkit-MIT.txt](CommunityToolkit-MIT.txt), [CommunityToolkit-ThirdPartyNotices.txt](CommunityToolkit-ThirdPartyNotices.txt) | Unmodified `License.md` and `ThirdPartyNotices.txt` from CommunityToolkit.Mvvm 8.4.2 NuGet package |
| [MaterialDesignInXaml-MIT.txt](MaterialDesignInXaml-MIT.txt) | [Toolkit LICENSE at package source commit 14223ece](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit/blob/14223ece627401f4e987fdd4ba2b1ac5674977ff/LICENSE) |
| [MaterialDesignIcons-LICENSE.txt](MaterialDesignIcons-LICENSE.txt) | [Material Design Icons upstream LICENSE](https://github.com/Templarian/MaterialDesign/blob/master/LICENSE), retrieved 2026-12-10; the toolkit does not identify an exact icon collection revision |
| [XamlBehaviors-MIT.txt](XamlBehaviors-MIT.txt) | [LICENSE at package source commit eaf05bcb](https://github.com/microsoft/XamlBehaviorsWpf/blob/eaf05bcb7395e3fbbb930f863180defc8e9928f7/LICENSE) |
| [Microsoft-DotNet-MIT.txt](Microsoft-DotNet-MIT.txt) | [dotnet/dotnet LICENSE.TXT at 11.0.1 package source commit d203efbc](https://github.com/dotnet/dotnet/blob/d203efbcc95e6e682202de9bfe890a1bfd20a3f9/LICENSE.TXT) |
| [Microsoft-Notices-E3A241A6CF35.txt](Microsoft-Notices-E3A241A6CF35.txt) | `THIRD-PARTY-NOTICES.TXT` from each listed Microsoft.Extensions.* 11.0.0 package; copies are byte-identical |
| [Microsoft-Notices-51FE2CC0347F.txt](Microsoft-Notices-51FE2CC0347F.txt) | `THIRD-PARTY-NOTICES.TXT` from each listed System.* 11.0.1 package; copies are byte-identical |
| [DotNet-Runtime-MIT.txt](DotNet-Runtime-MIT.txt), [DotNet-Runtime-ThirdPartyNotices.txt](DotNet-Runtime-ThirdPartyNotices.txt) | `LICENSE.TXT` and `THIRD-PARTY-NOTICES.TXT` from Microsoft.NETCore.App.Runtime.win-x64 10.0.16 |
| [WindowsDesktop-Runtime-MIT.txt](WindowsDesktop-Runtime-MIT.txt) | `LICENSE` from Microsoft.WindowsDesktop.App.Runtime.win-x64 10.0.16 |
| [Wpf-ThirdPartyNotices.txt](Wpf-ThirdPartyNotices.txt) | [WPF v10.0.16 THIRD-PARTY-NOTICES.TXT](https://github.com/dotnet/wpf/blob/v10.0.16/THIRD-PARTY-NOTICES.TXT), supplementing the runtime package |
| [WinForms-ThirdPartyNotices.txt](WinForms-ThirdPartyNotices.txt) | [Windows Forms v10.0.16 THIRD-PARTY-NOTICES.TXT](https://github.com/dotnet/winforms/blob/v10.0.16/THIRD-PARTY-NOTICES.TXT), supplementing the runtime package |

Microsoft package copyright metadata is retained in the inventory alongside the complete upstream MIT license. Repository-wide notices may cover more components than this application uses. They have not been trimmed to avoid dropping upstream attribution.

Version evidence: the Release Windows-x64 `.deps.json`, installed package `.nuspec` files, runtime-pack licenses, and embedded theme resource names were inspected on 2026-12-10. The toolkit's assembly contains Roboto resources; optional Noto font content in the NuGet package is not part of that embedded font set. The bundled Roboto font metadata, rather than a current unrelated font release, identifies its Apache 2.0 terms.

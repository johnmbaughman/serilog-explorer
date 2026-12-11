# Publish and try the standalone application

The Windows x64 publish profile produces **one self-contained `SerilogExplorer.exe`**. The .NET and WPF runtimes are included, so the machine running that EXE does not need the SDK or a separate .NET installation.

## Build the EXE

From the repository root on a Windows development machine with the .NET 10 SDK:

```powershell
dotnet publish src/SerilogExplorer/SerilogExplorer.csproj -c Release -p:PublishProfile=Windows-x64
```

The result is:

```text
artifacts\publish\win-x64\SerilogExplorer.exe
```

Copy that EXE wherever you want to try it. You do not need to copy DLLs, `appsettings.json`, or the build output folder beside it. The sample logs are optional files for exploring the viewer, not application dependencies.

When redistributing the application, also provide `LICENSE`, `THIRD-PARTY-NOTICES.md`, `SERILOG-NOTICES.md`, and the complete `licenses/` directory. The single-file format describes runtime dependencies; accompanying legal materials are still required. The [third-party inventory](../THIRD-PARTY-NOTICES.md) covers the included libraries, runtimes, fonts, and icons, including the replacement artwork's Serilog reference history. Confirm applicable artwork permissions before public distribution. Rebuild the EXE after replacing the icon; updating a file in the repository does not change an already published application.

To collect the legal materials into a companion archive from the repository root:

```powershell
Compress-Archive -Path LICENSE,THIRD-PARTY-NOTICES.md,SERILOG-NOTICES.md,licenses -DestinationPath artifacts/publish/SerilogExplorer-legal.zip -Force
```

Keep its extracted files with a distribution so the relative links between notices and license texts work. Recheck the inventory against the published dependency manifest after changing package or runtime versions. This legal-materials archive does not include the application and does not resolve artwork permissions.

The [publish profile](../src/SerilogExplorer/Properties/PublishProfiles/Windows-x64.pubxml) bundles native libraries, embeds debug information, and leaves trimming disabled for WPF/configuration compatibility. It currently selects the .NET/WPF 10.0.16 runtime packs. The JSON dependency is explicitly patched to System.Text.Json 11.0.1. Recheck dependency/runtime advisories when refreshing those versions; rebuilding a self-contained EXE is how its included runtime gets updated.

## Try it in Windows Sandbox

1. Build the EXE on your development machine.
2. Copy **only `SerilogExplorer.exe`** into Windows Sandbox and launch it. No SDK installation should be needed.
3. Optionally copy [checkout-demo.txt](../examples/checkout-demo.txt) and [worker-demo.txt](../examples/worker-demo.txt) into the Sandbox too.
4. In the app, choose **Open…**, select the checkout file, choose **Serilog Explorer** as its template, and open it. Expect 12 entries with no parsing warnings.
5. Try the README's [filter example](../README.md#a-filtering-example), inspect **Formatted trace** and **Raw entry**, and switch between Light and Dark.
6. Close and reopen the EXE within the same Sandbox session. The appearance choice and recent-file history should still be there.

Inside the Sandbox, settings and logs belong to its user profile:

```text
%LOCALAPPDATA%\SerilogExplorer
```

The app creates this directory on first launch. It seeds a missing `appsettings.json` from the EXE's embedded defaults and initializes the template catalog. Existing per-user files are retained. If legacy settings are deliberately placed beside the EXE, they take priority over embedded defaults when the corresponding user file is missing.

Sandbox contents are temporary. Copy out any observations or logs you want to keep before closing the Sandbox. Settings there are separate from the host profile.

Single-file publishing still allows .NET to extract bundled native libraries into its temporary cache, normally under `%TEMP%\.net` on Windows. This is normal runtime behavior; you still distribute just the one EXE. See Microsoft's [single-file deployment guidance](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview#other-considerations).

## Repeat the local smoke check

On the development machine, run:

```powershell
pwsh -File scripts/Verify-SingleFilePublish.ps1
```

The [verification script](../scripts/Verify-SingleFilePublish.ps1) copies only the EXE into a fixture directory under ignored `artifacts/package-smoke/`. It launches with isolated LocalAppData and bundle-cache paths, points external .NET roots at a nonexistent directory, verifies that the WPF native dependency loads from the bundle cache, and checks for installed shared-runtime modules. It then tests fresh-profile seeding, clean exit, an edited profile on restart, and byte-for-byte preservation of those edits. It closes only the processes it launches and records the checksum and evidence in `result.json`.

This local check runs on a machine that has .NET installed; it complements the user's clean Windows Sandbox check and does not claim to replace it.

## Run desktop regression tests against the EXE

The UI suite can target the publish folder instead of its normal development build. First publish as above and build the UI test project, then run it on an unlocked desktop:

```powershell
dotnet build tests/SerilogExplorer.UiTests -c Release
$previousUiAppDirectory = $env:SERILOG_EXPLORER_UI_APP_DIRECTORY
try {
    $env:SERILOG_EXPLORER_UI_APP_DIRECTORY = (Resolve-Path artifacts/publish/win-x64).Path
    dotnet test tests/SerilogExplorer.UiTests -c Release --no-build
}
finally {
    $env:SERILOG_EXPLORER_UI_APP_DIRECTORY = $previousUiAppDirectory
}
```

Each scenario copies the single EXE into its own fixture and uses isolated settings. Cases specifically exercising legacy or malformed configuration deliberately create those sidecars as part of their test setup. Test output records the application source directory so package runs can be distinguished from development-build runs. Do not run this suite alongside other desktop checks.

[Back to the usage guide](../README.md)

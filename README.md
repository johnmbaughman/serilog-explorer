# Serilog Explorer

A .NET 10 WPF viewer for plain-text Serilog files. Stage 1 supplies the application foundation: a Material Design shell, CommunityToolkit MVVM wiring, configured rolling-file diagnostics, and success/failure tests. File loading, parsing, browsing, and filtering follow in later stages.

See [the initial plan](initial-start-plan.md) for scope and acceptance criteria.

## Build, run, and test

Requires Windows and the .NET 10 SDK with WPF build support (or Visual Studio with the .NET desktop development workload).

```powershell
dotnet build SerilogExplorer.slnx -c Release
dotnet run --project src/SerilogExplorer -c Release
dotnet test SerilogExplorer.slnx -c Release
```

The application starts with an empty shell. There is no file-opening command yet. Tests include a small STA-thread WPF smoke check, so the test suite also requires Windows.

### FlaUI UI tests

`SerilogExplorer.UiTests` uses FlaUI.UIA3 to launch and inspect the real application. It covers the initial shell and normal shutdown, plus the error dialog and nonzero exit for malformed configuration. The project builds and copies the application automatically; each test runs a temporary copy so configuration failure tests leave the built application unchanged.

Run UI tests on an unlocked, interactive Windows desktop. They open windows and briefly bring them to the foreground. Tests run serially within the UI test project and close only the processes they launch. Screenshots can be affected by other windows covering the app, so avoid interacting with the desktop while they run.

```powershell
# Unit tests and the in-process WPF smoke check
dotnet test tests/SerilogExplorer.Tests -c Release

# Process-based FlaUI UI tests
dotnet test tests/SerilogExplorer.UiTests -c Release --logger "console;verbosity=normal"
```

Each UI scenario writes its result and best-effort `window.png` and `automation.txt` diagnostics under `tests/SerilogExplorer.UiTests/bin/<configuration>/net10.0-windows/artifacts/ui-tests/<scenario>-<id>/`. Failures also write `failure.txt`. The test output prints the artifact directory and reports capture problems without replacing the original test failure. Generated artifacts are ignored by Git. These checks complement manual visual review; they are not pixel-comparison tests.

## Application logs

Diagnostic files are written to `%LOCALAPPDATA%\SerilogExplorer\logs\SerilogExplorer-yyyyMMdd.log`, independently of the working directory. The application loads `appsettings.json` from its executable directory. That configuration is copied on build and publish; its file-sink `path` must be a file name, which startup resolves into the user log directory.

Logs roll daily, permit shared file access, include source context, and flush on orderly shutdown. The configured template is:

```text
[{Timestamp:yyyy/MM/dd HH:mm:ss} {Level}] : {SourceContext} : {Message:lj} {NewLine}{Exception}{NewLine}
```

Missing or malformed configuration and log-directory setup failures produce a startup error and a nonzero exit. Serilog sink write failures after initialization follow Serilog's default best-effort behavior; they do not promise a startup error or durable delivery. Logs from this application will be the dogfooding input for the later viewer stages.

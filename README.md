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

## Application logs

Diagnostic files are written to `%LOCALAPPDATA%\SerilogExplorer\logs\SerilogExplorer-yyyyMMdd.log`, independently of the working directory. The application loads `appsettings.json` from its executable directory. That configuration is copied on build and publish; its file-sink `path` must be a file name, which startup resolves into the user log directory.

Logs roll daily, permit shared file access, include source context, and flush on orderly shutdown. The configured template is:

```text
[{Timestamp:yyyy/MM/dd HH:mm:ss} {Level}] : {SourceContext} : {Message:lj} {NewLine}{Exception}{NewLine}
```

Missing or malformed configuration and log-directory setup failures produce a startup error and a nonzero exit. Serilog sink write failures after initialization follow Serilog's default best-effort behavior; they do not promise a startup error or durable delivery. Logs from this application will be the dogfooding input for the later viewer stages.

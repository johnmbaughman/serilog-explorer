[CmdletBinding()]
param(
    [string]$Executable = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts/publish/win-x64/SerilogExplorer.exe')
)

$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path $PSScriptRoot -Parent
$sourcePath = (Resolve-Path -LiteralPath $Executable).Path
$fixturePath = Join-Path $workspacePath ('artifacts/package-smoke/' + [guid]::NewGuid().ToString('N'))
$applicationPath = Join-Path $fixturePath 'app'
$localDataPath = Join-Path $fixturePath 'LocalAppData'
$bundleCachePath = Join-Path $fixturePath 'bundle-cache'
New-Item -ItemType Directory -Path $applicationPath -Force | Out-Null
$copiedExecutable = Join-Path $applicationPath 'SerilogExplorer.exe'
Copy-Item -LiteralPath $sourcePath -Destination $copiedExecutable

function Assert-Condition([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}

function Start-SmokeSession {
    $startInfo = [Diagnostics.ProcessStartInfo]::new($copiedExecutable)
    $startInfo.UseShellExecute = $false
    $startInfo.WorkingDirectory = $fixturePath
    $startInfo.EnvironmentVariables['LOCALAPPDATA'] = $localDataPath
    $startInfo.EnvironmentVariables['DOTNET_BUNDLE_EXTRACT_BASE_DIR'] = $bundleCachePath
    $startInfo.EnvironmentVariables['DOTNET_ROOT'] = Join-Path $fixturePath 'no-installed-dotnet'
    $startInfo.EnvironmentVariables['DOTNET_ROOT_X64'] = Join-Path $fixturePath 'no-installed-dotnet'
    $startInfo.EnvironmentVariables['DOTNET_MULTILEVEL_LOOKUP'] = '0'
    $process = [Diagnostics.Process]::Start($startInfo)
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(25)
        do {
            $process.Refresh()
            if ($process.HasExited) { throw "The packaged app exited during startup with code $($process.ExitCode)." }
            if ($process.MainWindowHandle -ne [IntPtr]::Zero) { break }
            Start-Sleep -Milliseconds 100
        } while ([DateTime]::UtcNow -lt $deadline)

        Assert-Condition ($process.MainWindowHandle -ne [IntPtr]::Zero) 'The packaged app did not create its window.'
        Assert-Condition ($process.MainWindowTitle -eq 'Serilog Explorer') "Unexpected startup window: $($process.MainWindowTitle)"
        $modules = @($process.Modules)
        $modules | Select-Object ModuleName,FileName | ConvertTo-Json -Depth 3 |
            Set-Content -LiteralPath (Join-Path $fixturePath 'modules.json') -Encoding utf8
        $native = @($modules | Where-Object ModuleName -eq 'PresentationNative_cor3.dll')
        Assert-Condition ($native.Count -eq 1) 'Could not identify the loaded WPF native library.'
        $runtimePath = $native[0].FileName
        $expectedPrefix = [IO.Path]::GetFullPath($bundleCachePath) + [IO.Path]::DirectorySeparatorChar
        Assert-Condition ($runtimePath.StartsWith($expectedPrefix, [StringComparison]::OrdinalIgnoreCase)) 'The app did not load its WPF native library from the isolated bundle cache.'
        $installedRuntimePrefix = [IO.Path]::GetFullPath((Join-Path $env:ProgramFiles 'dotnet/shared')) + [IO.Path]::DirectorySeparatorChar
        Assert-Condition (@($modules | Where-Object { $_.FileName.StartsWith($installedRuntimePrefix, [StringComparison]::OrdinalIgnoreCase) }).Count -eq 0) 'An installed shared-runtime module was loaded.'
        $runtimeVersion = $native[0].FileVersionInfo.ProductVersion

        Assert-Condition ($process.CloseMainWindow()) 'The packaged window did not accept the close request.'
        Assert-Condition ($process.WaitForExit(10000)) 'The packaged app did not exit after closing.'
        Assert-Condition ($process.ExitCode -eq 0) "The packaged app exited with code $($process.ExitCode)."
        [pscustomobject]@{ BundledNativePath = $runtimePath; BundledNativeVersion = $runtimeVersion; ExitCode = $process.ExitCode }
    }
    finally {
        if (!$process.HasExited) {
            $process.CloseMainWindow() | Out-Null
            if (!$process.WaitForExit(5000)) { $process.Kill(); $process.WaitForExit() }
        }
        $process.Dispose()
    }
}

$first = Start-SmokeSession
$settingsPath = Join-Path $localDataPath 'SerilogExplorer'
$configurationPath = Join-Path $settingsPath 'appsettings.json'
$catalogPath = Join-Path $settingsPath 'viewer-settings.json'
$configuration = Get-Content -LiteralPath $configurationPath -Raw | ConvertFrom-Json
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
Assert-Condition ($configuration.Serilog.Using -contains 'Serilog.Sinks.File') 'The embedded default logging configuration was not seeded.'
Assert-Condition ($catalog.templates.Count -eq 2) 'The default template catalog was not initialized.'
Assert-Condition ($catalog.appearance -eq 'Light') 'A new profile did not retain the Light default.'
Assert-Condition (@(Get-ChildItem -LiteralPath (Join-Path $settingsPath 'logs') -Filter 'SerilogExplorer-*.log').Count -gt 0) 'The bundled logger did not create its diagnostic file.'

$configuration.Reading.colorScheme = 'Smoke scheme'
$configuration.Reading.schemes = @([ordered]@{ name = 'Smoke scheme'; warning = '#FBBF24' })
$catalog.appearance = 'Dark'
[IO.File]::WriteAllText($configurationPath, ($configuration | ConvertTo-Json -Depth 20))
[IO.File]::WriteAllText($catalogPath, ($catalog | ConvertTo-Json -Depth 20))
$configurationHash = (Get-FileHash -LiteralPath $configurationPath -Algorithm SHA256).Hash
$catalogHash = (Get-FileHash -LiteralPath $catalogPath -Algorithm SHA256).Hash
$second = Start-SmokeSession
Assert-Condition ((Get-FileHash -LiteralPath $configurationPath -Algorithm SHA256).Hash -eq $configurationHash) 'Restart replaced the existing configuration.'
Assert-Condition ((Get-FileHash -LiteralPath $catalogPath -Algorithm SHA256).Hash -eq $catalogHash) 'Restart replaced the existing viewer settings.'
$applicationFiles = @(Get-ChildItem -LiteralPath $applicationPath -File)
Assert-Condition ($applicationFiles.Count -eq 1 -and $applicationFiles[0].Name -eq 'SerilogExplorer.exe') 'The application directory contains more than the single executable.'

$evidence = [ordered]@{
    Executable = $sourcePath
    Bytes = (Get-Item -LiteralPath $sourcePath).Length
    SHA256 = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash
    BundledNativeVersion = $first.BundledNativeVersion
    BundledNativeModule = $first.BundledNativePath
    FreshProfileSeeded = $true
    ExistingSettingsPreserved = $true
    ExecutableDirectoryFiles = $applicationFiles.Count
    ExitCodes = @($first.ExitCode, $second.ExitCode)
    CleanWindowsSandboxTest = 'Reserved for the user; this is a local isolated-profile smoke check.'
}
$reportPath = Join-Path $fixturePath 'result.json'
$evidence | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $reportPath -Encoding utf8
$evidence | ConvertTo-Json -Depth 5
Write-Output "Evidence: $reportPath"

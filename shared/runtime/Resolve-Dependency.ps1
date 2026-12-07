param(
    [ValidateSet('archipelago',
        'python',
        'ttyd')][string]$Kind = 'archipelago',
    [string]$AppRoot = $PSScriptRoot,
    [string]$Configured = ''
)
$ErrorActionPreference = 'Stop'
if ($env:TRACKER_DEPENDENCY_REQUEST) {
    $request = $env:TRACKER_DEPENDENCY_REQUEST | ConvertFrom-Json
    $Kind = $request.kind
    $AppRoot = $request.root
    $Configured = $request.configured
}
function Resolve-LocalPath([string]$value) {
    if (!$value) {
        return ''
    }
    $value = [Environment]::ExpandEnvironmentVariables($value.Trim('"'))
    if (![IO.Path]::IsPathRooted($value)) {
        $value = Join-Path $AppRoot $value
    }
    return $value
}
function Get-ArchipelagoFolders {

    $AppRoot
    Join-Path $AppRoot 'Archipelago'
    if ($env:SystemDrive) {
        Join-Path ($env:SystemDrive + '\') 'Archipelago'
    }
    $registryRoots = @(
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*'
    )
    foreach ($registryRoot in $registryRoots) {
        Get-ItemProperty -Path $registryRoot -ErrorAction SilentlyContinue |
            Where-Object {
                $_.DisplayName -like '*Archipelago*'
            } | ForEach-Object {
                if ($_.InstallLocation) {
                    $_.InstallLocation.Trim('"')
                }
                if ($_.DisplayIcon) {
                    $icon = ($_.DisplayIcon -replace ',\s*-?\d+$',
                        '').Trim('"')
                    Split-Path -Parent $icon
                }
            }
    }
    foreach ($base in @($env:ProgramData,
            $env:ProgramFiles,
            ${env:ProgramFiles(x86)},
            $env:LOCALAPPDATA)) {
        if ($base) {
            Join-Path $base 'Archipelago'
        }
    }
    if ($env:LOCALAPPDATA) {
        Join-Path $env:LOCALAPPDATA 'Programs\Archipelago'
    }
    foreach ($command in @(Get-Command ArchipelagoLauncher.exe -CommandType Application -ErrorAction SilentlyContinue)) {
        Split-Path -Parent $command.Source
    }
}
function Test-Dependency([string]$path) {
    if (!$path -or !(Test-Path -LiteralPath $path -PathType Leaf)) {
        return $false
    }
    if ($Kind -eq 'archipelago') {
        $directory = Split-Path -Parent $path
        return ((Split-Path -Leaf $path) -eq 'ArchipelagoLauncher.exe' -and
            (Test-Path -LiteralPath (Join-Path $directory 'lib\library.zip')) -and
            @(Get-ChildItem -LiteralPath $directory -Filter 'python3*.dll').Count -gt 0)
    }
    if ($Kind -eq 'ttyd') {
        return [IO.Path]::GetExtension($path) -eq '.apworld'
    }
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = $path
    $start.Arguments = '-c "import sys,struct;sys.exit(0 if sys.version_info[:2]==(3,13) and struct.calcsize(''P'')==8 else 1)"'
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $process = New-Object Diagnostics.Process
    $process.StartInfo = $start
    try {
        $null = $process.Start()
        if (!$process.WaitForExit(3000)) {
            $process.Kill()
            return $false
        }
        return $process.ExitCode -eq 0
    }
    catch {
        return $false
    }
    finally {
        $process.Dispose()
    }
}
$candidates = @((Resolve-LocalPath $Configured))
if ($Kind -eq 'python') {
    $candidates += Join-Path $AppRoot 'python\python.exe'
    foreach ($key in @('HKCU:\Software\Python\PythonCore\3.13\InstallPath',
            'HKLM:\Software\Python\PythonCore\3.13\InstallPath')) {
        if (Test-Path $key) {
            try {
                $item = Get-Item $key -ErrorAction Stop
            }
            catch {
                continue
            }
            $candidates += $item.GetValue('ExecutablePath')
            if ($item.GetValue('')) {
                $candidates += Join-Path $item.GetValue('') 'python.exe'
            }
        }
    }
    foreach ($base in @($env:LOCALAPPDATA,
            $env:ProgramFiles)) {
        if ($base) {
            $candidates += Join-Path $base 'Programs\Python\Python313\python.exe'
            $candidates += Join-Path $base 'Python313\python.exe'
        }
    }
    $launcher = Get-Command py.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($launcher) {

        $launchInfo = New-Object Diagnostics.ProcessStartInfo
        $launchInfo.FileName = $launcher.Source
        $launchInfo.Arguments = '-3.13 -c "import sys;print(sys.executable)"'
        $launchInfo.UseShellExecute = $false
        $launchInfo.CreateNoWindow = $true
        $launchInfo.RedirectStandardOutput = $true
        $launchInfo.RedirectStandardError = $true
        $probe = [Diagnostics.Process]::Start($launchInfo)
        try {
            if ($probe.WaitForExit(3000)) {
                if ($probe.ExitCode -eq 0) {
                    $candidates += $probe.StandardOutput.ReadToEnd().Trim()
                }
            }
            else {
                $probe.Kill()
            }
        }
        finally {
            $probe.Dispose()
        }
    }
    $candidates += @(Get-Command python.exe -CommandType Application -ErrorAction SilentlyContinue | ForEach-Object {
            $_.Source
        } | Where-Object {
            $_ -notlike '*\WindowsApps\*'
        })
}
else {
    if ($Kind -eq 'ttyd') {
        $candidates += Join-Path $AppRoot 'ttyd.apworld'
    }
    foreach ($directory in @(Get-ArchipelagoFolders | Select-Object -Unique)) {
        if (!$directory) {
            continue
        }
        $name = if ($Kind -eq 'ttyd') {
            'custom_worlds\ttyd.apworld'
        }
        else {
            'ArchipelagoLauncher.exe'
        }
        $candidates += Join-Path $directory $name
    }
}
foreach ($candidate in @($candidates | Select-Object -Unique)) {
    if (Test-Dependency $candidate) {
        Write-Output ([IO.Path]::GetFullPath($candidate))
        exit 0
    }
}
exit 0

param([string]$CounterRoot,
    [string]$DataRoot,
    [int]$ParentId,
    [string]$Session,
    [switch]$Once)
$ErrorActionPreference = 'Stop'
if (!$DataRoot) {
    $DataRoot = $CounterRoot
}
$taskStatusDir = Join-Path (Join-Path $DataRoot 'tracker_status') $Session
New-Item -ItemType Directory -Force -Path $taskStatusDir | Out-Null
function Test-CounterRunning {
    if ($Once) {
        return [DateTime]::UtcNow -lt $taskDeadline
    }
    return (Get-Process -Id $ParentId -ErrorAction SilentlyContinue) -and !(Test-Path -LiteralPath (Join-Path (Join-Path $DataRoot 'tracker_status') ('stop-' + $Session)))
}
function Quote-Argument([string]$value) {
    return '"' + [regex]::Replace([regex]::Replace($value,
            '(\\*)"',
            '$1$1\"'),
        '(\\+)$',
        '$1$1') + '"'
}
$taskConfig = Get-Content -LiteralPath (Join-Path $DataRoot 'APSettings.json') -Raw | ConvertFrom-Json
$taskChildren = @{
}
$taskDeadline = [DateTime]::UtcNow.AddSeconds(45)
try {
    while (Test-CounterRunning) {
        foreach ($taskGame in $taskConfig.games) {
            $taskSlot = [string]$taskGame.slot
            if ($taskChildren.ContainsKey($taskSlot)) {
                continue
            }
            $taskStart = New-Object System.Diagnostics.ProcessStartInfo
            $taskStart.FileName = 'powershell.exe'
            $taskArguments = @('-NoProfile',
                '-NonInteractive',
                '-ExecutionPolicy',
                'Bypass',
                '-File',
                (Join-Path $PSScriptRoot 'TrackerRuntime.ps1'),
                '-ScriptFile',
                (Join-Path $PSScriptRoot 'TrackerRuntime.py'),
                '-CounterRoot',
                $CounterRoot,
                '-DataRoot',
                $DataRoot,
                '-Slot',
                $taskSlot,
                '-Session',
                $Session)
            $taskStart.Arguments = ($taskArguments | ForEach-Object {
                    Quote-Argument $_
                }) -join ' '
            $taskStart.UseShellExecute = $false
            $taskStart.CreateNoWindow = $true
            $taskStart.RedirectStandardOutput = $true
            $taskStart.RedirectStandardError = $true
            $taskProcess = [Diagnostics.Process]::Start($taskStart)
            $taskChildren[$taskSlot] = @{
                Process = $taskProcess
                Out     = $taskProcess.StandardOutput.ReadToEndAsync()
                Err     = $taskProcess.StandardError.ReadToEndAsync()
            }
        }
        foreach ($taskSlot in $taskChildren.Keys) {
            $taskChild = $taskChildren[$taskSlot]
            if ($taskChild.Process.HasExited) {
                $taskSafeSlot = [regex]::Replace($taskSlot,
                    '[<>:"/\\|?*]',
                    '_')
                $taskError = $taskChild.Out.Result + $taskChild.Err.Result
                [IO.File]::WriteAllText((Join-Path $taskStatusDir ($taskSafeSlot + '.startup.log')),
                    $taskError)
                $taskStatus = @{
                    session = $Session
                    updated = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
                    status  = 'error'
                    message = ('Bridge process exited. See ' + $taskSafeSlot + '.startup.log. ' + $taskError.Substring(0,
                            [Math]::Min(500,
                                $taskError.Length)))
                } | ConvertTo-Json -Compress
                [IO.File]::WriteAllText((Join-Path $taskStatusDir ($taskSafeSlot + '.json')),
                    $taskStatus)
            }
        }
        Start-Sleep -Seconds 2
    }
}
catch {
    [IO.File]::WriteAllText((Join-Path $taskStatusDir 'supervisor.log'),
        ($_ | Out-String))
}
finally {
    foreach ($taskChild in $taskChildren.Values) {
        if (!$taskChild.Process.HasExited) {
            $taskChild.Process.Kill()
            $taskChild.Process.WaitForExit()
        }
        $taskChild.Process.Dispose()
    }
}

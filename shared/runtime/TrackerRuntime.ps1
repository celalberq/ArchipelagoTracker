param([string]$ScriptFile,
    [string]$CounterRoot,
    [string]$DataRoot,
    [string]$Slot,
    [string]$Session)
$ErrorActionPreference = 'Stop'
if (!$DataRoot) {
    $DataRoot = $CounterRoot
}
$taskConfig = Get-Content -LiteralPath (Join-Path $DataRoot 'APSettings.json') -Raw | ConvertFrom-Json
$dependencyArguments = @{
    Kind = 'archipelago'
    AppRoot = $CounterRoot
    Configured = $taskConfig.universal_tracker.executable_path
}
$taskExe = & (Join-Path $PSScriptRoot 'Resolve-Dependency.ps1') @dependencyArguments
if (!$taskExe -or !(Test-Path -LiteralPath $taskExe)) {
    throw 'Configure an existing Archipelago launcher executable in Universal Tracker settings.'
}
$taskInstall = Split-Path -Parent $taskExe
$taskDll = Get-ChildItem -LiteralPath $taskInstall -Filter 'python3*.dll' | Where-Object {
    $_.Name -match '^python3[0-9]+\.dll$'
} | Select-Object -First 1
if (!$taskDll) {
    throw 'No bundled Python runtime found beside the Archipelago executable.'
}
$taskDllEscaped = $taskDll.FullName.Replace('\',
    '\\')
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class APython
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern bool SetDllDirectory(string path);

    [DllImport("$taskDllEscaped",
        CallingConvention = CallingConvention.Cdecl,
        CharSet = CharSet.Unicode)]
    public static extern void Py_SetPath(string path);

    [DllImport("$taskDllEscaped", CallingConvention = CallingConvention.Cdecl)]
    public static extern void Py_Initialize();

    [DllImport("$taskDllEscaped", CallingConvention = CallingConvention.Cdecl)]
    public static extern int PyRun_SimpleString(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string code);
}
"@
[APython]::SetDllDirectory((Join-Path $taskInstall 'lib')) | Out-Null
[APython]::Py_SetPath("$taskInstall\lib\library.zip;$taskInstall\lib;$taskInstall")
[APython]::Py_Initialize()
if ($CounterRoot) {
    $taskJson = @{
        COUNTER_ROOT      = $CounterRoot
        COUNTER_DATA_ROOT = $DataRoot
        COUNTER_SLOT      = $Slot
        COUNTER_SESSION   = $Session
        COUNTER_AP_EXE    = $taskExe
    } | ConvertTo-Json -Compress
    $taskEncoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($taskJson))
    $bootstrap = @"
import os
import json
import base64
os.environ.update(json.loads(base64.b64decode('$taskEncoded')))
"@
    [APython]::PyRun_SimpleString($bootstrap) | Out-Null
}
exit [APython]::PyRun_SimpleString([IO.File]::ReadAllText($ScriptFile))

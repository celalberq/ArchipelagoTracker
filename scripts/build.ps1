param([ValidateSet('all',
        'archipelago',
        'spicy',
        'ttyd')][string]$App = 'all',
    [string]$Godot = $env:GODOT_EXE,
    [string]$Template = $env:GODOT_TEMPLATE)
$ErrorActionPreference = 'Stop'
$taskArguments = @('-3',
    (Join-Path $PSScriptRoot 'build.py'),
    '--app',
    $App)
if ($Godot) {
    $taskArguments += @('--godot',
        $Godot)
}
if ($Template) {
    $taskArguments += @('--template',
        $Template)
}
& py @taskArguments
if ($LASTEXITCODE -ne 0) {
    throw 'Build failed.'
}

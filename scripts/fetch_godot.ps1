$ErrorActionPreference = 'Stop'
$taskTools = Join-Path (Split-Path -Parent $PSScriptRoot) '.tools\godot-4.6.2'
New-Item -ItemType Directory -Force -Path $taskTools | Out-Null
$taskRelease = 'https://github.com/godotengine/godot-builds/releases/download/4.6.2-stable'
$taskAssets = @{
    'Godot_v4.6.2-stable_win64.exe.zip'        = '14293422efb54b24a51f79d4cb55ab4001ef3d936e064a6c8af32e1f984024be'
    'Godot_v4.6.2-stable_export_templates.tpz' = '942366dc4e27e7686a99da4d3cfb1b8ae8d3eb9444f6d8217eef16245b599ef2'
}
foreach ($taskName in $taskAssets.Keys) {
    $taskFile = Join-Path $taskTools $taskName
    if (!(Test-Path -LiteralPath $taskFile)) {
        Invoke-WebRequest -Uri "$taskRelease/$taskName" -OutFile $taskFile
    }
    if ((Get-FileHash -LiteralPath $taskFile -Algorithm SHA256).Hash.ToLowerInvariant() -ne $taskAssets[$taskName]) {
        throw "Checksum mismatch: $taskFile"
    }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($taskEntry in @(
        @('Godot_v4.6.2-stable_win64.exe.zip',
            'Godot_v4.6.2-stable_win64.exe',
            'Godot.exe'),
        @('Godot_v4.6.2-stable_export_templates.tpz',
            'templates/windows_release_x86_64.exe',
            'windows_release_x86_64.exe')
    )) {
    $taskZip = [IO.Compression.ZipFile]::OpenRead((Join-Path $taskTools $taskEntry[0]))
    try {
        $taskMember = $taskZip.GetEntry($taskEntry[1])
        if (!$taskMember) {
            throw "Expected release member missing: $($taskEntry[1])"
        }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($taskMember,
            (Join-Path $taskTools $taskEntry[2]),
            $true)
    }
    finally {
        $taskZip.Dispose()
    }
}
$env:GODOT_EXE = Join-Path $taskTools 'Godot.exe'
$env:GODOT_TEMPLATE = Join-Path $taskTools 'windows_release_x86_64.exe'
if ($env:GITHUB_ENV) {
    "GODOT_EXE=$env:GODOT_EXE" | Add-Content -LiteralPath $env:GITHUB_ENV
    "GODOT_TEMPLATE=$env:GODOT_TEMPLATE" | Add-Content -LiteralPath $env:GITHUB_ENV
}
Write-Output "Godot tools ready in $taskTools"

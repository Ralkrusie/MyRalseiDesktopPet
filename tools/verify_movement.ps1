param(
    [string]$Executable = 'Ralsei.Legacy.exe',
    [ValidateSet('movement','interaction','through','ghost','favorites','events','chapters','schedule','fleet','solo','window','scarf','desktop','startup','volume','social','gallery','recovery','performance')][string]$Suite = 'movement',
    [string]$ReportDirectory,
    [ValidatePattern('^[a-zA-Z0-9_]+$')][string[]]$Actions
)
$ErrorActionPreference = 'Stop'
$Suite = $Suite.ToLowerInvariant()
if ($Actions -and $Suite -notin 'chapters','schedule','fleet') { throw '-Actions selects a chapter entry or fleet scenario.' }
if ($Suite -eq 'fleet' -and $Actions -and ($Actions.Count -ne 1 -or $Actions[0] -notin 'roster','large','opacity','hotkeys','state','capacity')) {
    throw 'The available fleet scenarios are roster, large, opacity, hotkeys, state and capacity.'
}
$project = Split-Path -Parent $PSScriptRoot
$binary = (Resolve-Path -LiteralPath (Join-Path $project $Executable)).Path
$tmpRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$testDir = Join-Path $tmpRoot ('ralsei-movement-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $testDir
try {
    $assemblyName = [Reflection.AssemblyName]::GetAssemblyName($binary).Name
    Copy-Item -LiteralPath $binary -Destination (Join-Path $testDir ($assemblyName + '.exe'))
    $assets = New-Item -ItemType Directory -Path (Join-Path $testDir 'assets')
    Copy-Item -LiteralPath (Join-Path $project 'assets/sprites') -Destination $assets.FullName -Recurse
    if (Test-Path -LiteralPath (Join-Path $project 'assets/sounds')) {
        Copy-Item -LiteralPath (Join-Path $project 'assets/sounds') -Destination $assets.FullName -Recurse
    }
    if (Test-Path -LiteralPath (Join-Path $project 'assets/scenes')) {
        Copy-Item -LiteralPath (Join-Path $project 'assets/scenes') -Destination $assets.FullName -Recurse
    }
    Copy-Item -LiteralPath (Join-Path $project 'pet.config.json') -Destination $testDir
    $testConfig = Join-Path $testDir 'pet.config.json'
    $settings = Get-Content -LiteralPath $testConfig -Raw -Encoding UTF8 | ConvertFrom-Json
    $settings | Add-Member -Force -NotePropertyName multiplayerEnabled -NotePropertyValue ($Suite -notin 'solo','movement','window','scarf','desktop','recovery','performance')
    $settings | Add-Member -Force -NotePropertyName desktopOnly -NotePropertyValue $false
    $settings | Add-Member -Force -NotePropertyName obsEnabled -NotePropertyValue $false
    [IO.File]::WriteAllText($testConfig, ($settings | ConvertTo-Json -Depth 100), [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $runner = Join-Path $testDir 'MovementCheck.exe'
    $manifest = Join-Path $project 'src/app.manifest'
    $extra = @()
    if ($Suite -in 'fleet','solo','interaction','through','favorites','ghost','window','scarf','desktop','startup','volume','movement','chapters','social','gallery','recovery','performance') {
        $extra = @('/main:FleetCheck', (Join-Path $PSScriptRoot 'FleetCheck.cs'), (Join-Path $PSScriptRoot 'FleetStateCheck.cs'))
    }
    if ($Suite -eq 'favorites') {
        $extra += @('/define:FAVORITES_CHECK', (Join-Path $PSScriptRoot 'FavoritesCheck.cs'))
    }
    if ($Suite -eq 'gallery') {
        $extra += @('/define:GALLERY_CHECK', (Join-Path $PSScriptRoot 'GalleryCheck.cs'))
    }
    if ($Suite -eq 'recovery') {
        $extra += @('/define:RECOVERY_CHECK', (Join-Path $PSScriptRoot 'WindowSupportCheck.cs'), (Join-Path $PSScriptRoot 'RecoveryCheck.cs'))
    }
    if ($Suite -eq 'performance') {
        $extra += @('/define:PERFORMANCE_CHECK', (Join-Path $PSScriptRoot 'PerformanceCheck.cs'))
    }
    if ($Suite -eq 'window') {
        $extra += @('/define:WINDOW_CHECK', (Join-Path $PSScriptRoot 'WindowSupportCheck.cs'))
    }
    if ($Suite -eq 'scarf') {
        $extra += @('/define:SCARF_CHECK', (Join-Path $PSScriptRoot 'WindowSupportCheck.cs'), (Join-Path $PSScriptRoot 'ScarfCheck.cs'))
    }
    if ($Suite -eq 'desktop') {
        $extra += @('/define:DESKTOP_CHECK', (Join-Path $PSScriptRoot 'WindowSupportCheck.cs'), (Join-Path $PSScriptRoot 'DesktopLayerCheck.cs'))
    }
    if ($Suite -eq 'startup') {
        $extra += @('/define:STARTUP_CHECK', (Join-Path $PSScriptRoot 'StartupSettingsCheck.cs'))
    }
    if ($Suite -eq 'volume') {
        $extra += @('/define:VOLUME_CHECK', (Join-Path $PSScriptRoot 'VolumeCheck.cs'))
    }
    if ($Suite -eq 'social') {
        $extra += @('/define:SOCIAL_CHECK', (Join-Path $PSScriptRoot 'SocialCheck.cs'))
    }
    if ($Suite -in 'events','chapters','schedule') {
        $extra += @('/define:EVENT_CHECK', '/r:System.Web.Extensions.dll', (Join-Path $PSScriptRoot 'EventCheck.cs'), (Join-Path $PSScriptRoot 'ChapterCheck.cs'))
    }
    if ($Suite -eq 'schedule') {
        $extra += @('/define:SCHEDULE_CHECK', (Join-Path $PSScriptRoot 'ScheduleCheck.cs'))
    }
    & $compiler /nologo /target:winexe /codepage:65001 "/r:$binary" /r:System.Windows.Forms.dll /r:System.Drawing.dll "/win32manifest:$manifest" "/out:$runner" (Join-Path $PSScriptRoot 'MovementCheck.cs') (Join-Path $PSScriptRoot 'InteractionCheck.cs') @extra
    if ($LASTEXITCODE -ne 0) { throw 'Movement harness did not compile.' }
    if (!$ReportDirectory) {
        $ReportDirectory = if ($Suite -in 'schedule','fleet') { "verification/$Suite" } elseif ($Suite -in 'events','chapters') { 'verification/chapters' } else { 'verification/v4' }
    }
    if (![IO.Path]::IsPathRooted($ReportDirectory)) { $ReportDirectory = Join-Path $project $ReportDirectory }
    $null = [IO.Directory]::CreateDirectory($ReportDirectory)
    $reportName = if ($Suite -in 'events','chapters','schedule','fleet') { $Suite + '.json' } else { $Suite + '-revised.json' }
    $report = Join-Path $ReportDirectory $reportName
    $arguments = @(('"' + $report + '"'), $Suite) + $Actions
    $run = Start-Process -FilePath $runner -WorkingDirectory $testDir -ArgumentList ($arguments -join ' ') -WindowStyle Hidden -PassThru -Wait
    $result = Get-Content -LiteralPath $report -Encoding UTF8 -Raw | ConvertFrom-Json
    $result | Select-Object passed,@{ Name = 'checks'; Expression = { $_.checks.Count } },error | Format-List
    if ($run.ExitCode -ne 0 -or !$result.passed) { throw 'Desktop movement checks failed.' }
    if ($Suite -eq 'fleet' -and $Actions -contains 'capacity') {
        $restoreReport = Join-Path $ReportDirectory 'fleet-restore.json'
        $run = Start-Process -FilePath $runner -WorkingDirectory $testDir -ArgumentList ('"' + $restoreReport + '" fleet restore') -WindowStyle Hidden -PassThru -Wait
        $restored = Get-Content -LiteralPath $restoreReport -Encoding UTF8 -Raw | ConvertFrom-Json
        if ($run.ExitCode -ne 0 -or !$restored.passed) { throw $restored.error }
    }
}
finally {
    $target = (Resolve-Path -LiteralPath $testDir).Path
    if ([IO.Path]::GetDirectoryName($target).TrimEnd('\') -eq $tmpRoot.TrimEnd('\') -and
        [IO.Path]::GetFileName($target) -match '^ralsei-movement-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}

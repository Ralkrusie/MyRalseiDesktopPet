[CmdletBinding()]
param([switch]$NoPrompt, [switch]$Legacy, [switch]$NoRestore)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$name = if ($Legacy) { 'Ralsei.Legacy' } else { 'Ralsei' }
$target = Join-Path $PSScriptRoot "$name.exe"

function Test-TargetInUse {
    if (-not [IO.File]::Exists($target)) { return $false }
    if (Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target }) { return $true }
    try {
        $probe = [IO.File]::Open($target, 'Open', 'Write', 'None')
        $probe.Dispose()
        return $false
    } catch [IO.IOException] {
        if (($_.Exception.HResult -band 0xffff) -in 32, 33, 1224) { return $true }
        throw
    }
}

function Request-TargetRelease {
    $message = "$name.exe 正被占用。请在桌宠或托盘菜单选择退出，然后点「重试」继续更新。"
    if ($NoPrompt -or -not [Environment]::UserInteractive) { throw $message }
    Add-Type -AssemblyName System.Windows.Forms
    $answer = [Windows.Forms.MessageBox]::Show($message, '更新 Ralsei 桌宠', 'RetryCancel', 'Information')
    if ($answer -ne 'Retry') { throw '已取消构建。' }
}

while (Test-TargetInUse) { Request-TargetRelease }
if ($Legacy) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows .NET Framework 4.x compiler not found.' }
    $sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
    & $compiler /nologo /target:winexe /platform:anycpu /optimize+ /utf8output /warn:4 "/out:$target" /win32manifest:src/app.manifest /win32icon:assets/ralsei.ico /resource:src/obs.html,RalseiPet.obs.html /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll $sourceFiles
    if ($LASTEXITCODE -ne 0) { throw 'WinForms build failed.' }
    Copy-Item -LiteralPath 'Ralsei.exe.config' -Destination "$target.config"
} else {
    $publish = Join-Path $PSScriptRoot 'cross\out\local-win-x64'
    $options = @('publish', 'cross/Desktop/Ralsei.Desktop.csproj', '-c', 'Release', '-r', 'win-x64',
        '--self-contained', 'true', '-o', $publish, '-m:1', '-p:PublishSingleFile=true',
        '-p:UseSharedCompilation=false', '-p:DebugType=None', '-p:DebugSymbols=false')
    if ($NoRestore) { $options += '--no-restore' }
    & dotnet @options
    if ($LASTEXITCODE -ne 0) { throw 'Windows x64 publish failed.' }
    $binary = Join-Path $publish 'Ralsei.Desktop.exe'
    $check = Start-Process -FilePath $binary -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
    if ($check.ExitCode -ne 0) { throw 'Published app failed its asset check. Kept the previous executable.' }
    while (Test-TargetInUse) { Request-TargetRelease }
    if ([IO.File]::Exists($target)) {
        $backup = Join-Path $PSScriptRoot 'Ralsei.previous.exe'
        # The old .NET Framework program is a managed assembly. The new
        # self-contained entry point is a native apphost.
        try {
            $null = [Reflection.AssemblyName]::GetAssemblyName($target)
            $original = Join-Path $PSScriptRoot 'Ralsei.WinForms.exe'
            if (-not [IO.File]::Exists($original)) {
                $backup = $original
                Copy-Item -LiteralPath 'Ralsei.exe.config' -Destination "$original.config"
            }
        } catch [BadImageFormatException] { }
        [IO.File]::Replace($binary, $target, $backup)
        Write-Host "Previous executable saved to $backup"
    } else {
        [IO.File]::Move($binary, $target)
    }
}
Write-Host "Built $name.exe. Double-click it to start."

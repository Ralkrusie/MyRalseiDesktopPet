[CmdletBinding()]
param([switch]$NoPrompt)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows .NET Framework 4.x compiler not found.' }
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
$target = Join-Path $PSScriptRoot 'Ralsei.exe'

function Test-TargetInUse {
    if (-not [IO.File]::Exists($target)) { return $false }
    if (Get-Process -Name Ralsei -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target }) { return $true }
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
    $message = "Ralsei.exe 正被占用。请在桌宠或托盘菜单选择「退出桌宠程序」，然后点「重试」继续更新。"
    if ($NoPrompt -or -not [Environment]::UserInteractive) { throw $message }
    Add-Type -AssemblyName System.Windows.Forms
    $answer = [Windows.Forms.MessageBox]::Show($message, '更新 Ralsei 桌宠', 'RetryCancel', 'Information')
    if ($answer -ne 'Retry') { throw '已取消构建。' }
}

while ($true) {
    if (Test-TargetInUse) { Request-TargetRelease; continue }
    & $compiler /nologo /target:winexe /platform:anycpu /optimize+ /utf8output /warn:4 "/out:$target" /win32manifest:src/app.manifest /win32icon:assets/ralsei.ico /resource:src/obs.html,RalseiPet.obs.html /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll $sourceFiles
    if ($LASTEXITCODE -eq 0) { break }
    if (-not (Test-TargetInUse)) { throw 'Build failed.' }
    Request-TargetRelease
}
Write-Host 'Built Ralsei.exe. Double-click it to start.'

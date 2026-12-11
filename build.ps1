param([ValidatePattern('^[A-Za-z0-9.-]+\.exe$')][string]$OutputName = 'Ralsei.exe')
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows .NET Framework 4.x compiler not found.' }
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /utf8output /warn:4 "/out:$OutputName" /win32manifest:src/app.manifest /win32icon:assets/ralsei.ico /resource:src/obs.html,RalseiPet.obs.html /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll $sourceFiles
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Host "Built $OutputName. Double-click it to start."

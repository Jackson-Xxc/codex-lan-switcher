$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if (!(Test-Path -LiteralPath 'out\LanImages.exe')) { & .\build.ps1 }
    $sources = @(Get-ChildItem -Path 'src\*.cs','src\image-recovery\*.cs' -File | ForEach-Object {$_.FullName})
    & $compiler /nologo /codepage:65001 /platform:x64 /target:exe /main:RelayChecks /out:out\RelayChecks.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Xml.dll /resource:out\LanImages.exe,CodexLanSwitcher.LanImages.exe tests\RelayChecks.cs @sources
    if ($LASTEXITCODE) {throw 'Test build failed'}
    & .\out\RelayChecks.exe
    if ($LASTEXITCODE) {throw 'Tests failed'}
} finally { Pop-Location }

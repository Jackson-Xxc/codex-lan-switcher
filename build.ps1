# Windows x64, Windows PowerShell 5.1 / PowerShell 7, .NET Framework 4.8
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '需要 Windows x64 和 .NET Framework 4.8。' }
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Path 'out' -Force | Out-Null
    $common = @('/nologo','/codepage:65001','/optimize+','/platform:x64',
        '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll')
    & $compiler @common /target:exe /main:CodexLanSwitcher.RelayImages /out:out\LanImages.exe src\tools\RelayImages.cs src\image-recovery\Photo.cs
    if ($LASTEXITCODE) { throw '编译生图工具失败。' }
    $resources = @('/win32icon:assets\codex-lan-switcher.ico',
        '/resource:assets\codex-lan-switcher-icon.png,CodexLanSwitcher.AppIcon.png',
        '/resource:assets\window-close.svg,CodexLanSwitcher.WindowClose.svg',
        '/resource:assets\window-minimize.svg,CodexLanSwitcher.WindowMinimize.svg',
        '/resource:out\LanImages.exe,CodexLanSwitcher.LanImages.exe')
    $sources = @(Get-ChildItem -Path 'src\*.cs','src\image-recovery\*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
    & $compiler @common @resources /target:winexe /main:CodexLanSwitcher.Program /r:System.Xml.dll /out:out\CodexLanSwitcher.exe @sources
    if ($LASTEXITCODE) { throw '编译切换器失败。' }
    $hostResources = @($resources | Where-Object { $_ -notmatch 'LanImages.exe' })
    & $compiler @common @hostResources /target:winexe /main:CodexLanSwitcher.HostProgram /r:System.Xml.dll /out:out\StartHost.exe host\HostWindow.cs src\SharedControls.cs src\SwitcherNotice.cs
    if ($LASTEXITCODE) { throw '编译主机控制台失败。' }
    $app = (Resolve-Path -LiteralPath 'out\CodexLanSwitcher.exe').Path
    $scratch = Join-Path $PSScriptRoot ('out\selftest-' + [guid]::NewGuid().ToString('N'))
    $test = Start-Process -FilePath $app -ArgumentList @('--self-test', ('"'+$scratch+'"')) -WindowStyle Hidden -Wait -PassThru
    if ($test.ExitCode) { throw "配置切换自检失败，代码 $($test.ExitCode)" }
    $helper = Get-ChildItem -LiteralPath "$scratch\lan-image-tools" -Filter '*.exe' -File | Select-Object -First 1
    if ((Get-FileHash -LiteralPath $helper.FullName).Hash -ne (Get-FileHash 'out\LanImages.exe').Hash) { throw '内嵌生图工具校验失败。' }
    Write-Output "已通过隔离自检。程序位于 $app"
    Get-FileHash -Algorithm SHA256 -LiteralPath $app,'out\StartHost.exe'
} finally { Pop-Location }

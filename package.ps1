[CmdletBinding()]
param([switch]$Offline, [switch]$CheckPanelUpdate)

$ErrorActionPreference = 'Stop'
function Get-CodexLanBuildText([string]$Zh,[string]$En) {
    if ($env:CODEX_LAN_LANGUAGE -eq 'zh' -or
        (!$env:CODEX_LAN_LANGUAGE -and (Get-UICulture).TwoLetterISOLanguageName -eq 'zh')) {return $Zh}
    return $En
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$version = '2.8.2'
$vendor = Join-Path $PSScriptRoot 'out\vendor'
$output = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $PSScriptRoot ('out\stage-' + [guid]::NewGuid().ToString('N'))

# The packager and host must use the same reviewed upstream release.
$panelRepo = 'router-for-me/Cli-Proxy-API-Management-Center'
$hostSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'host\host.py'))
$panelVersion = [regex]::Match($hostSource, "(?m)^PANEL_VERSION = '(\d+\.\d+\.\d+)'").Groups[1].Value
$panelHash = [regex]::Match($hostSource, "(?m)^PANEL_SHA = '([a-f0-9]{64})'").Groups[1].Value
if (!$panelVersion -or !$panelHash) { throw (Get-CodexLanBuildText '无法读取 CPAMC 版本与校验值。' 'Cannot read the pinned CPAMC version or checksum.') }
if ($CheckPanelUpdate) {
    if ($Offline) { throw (Get-CodexLanBuildText '检查 CPAMC 上游版本需要联网，请去掉 -Offline。' 'Remove -Offline to check the latest CPAMC release.') }
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $latest = Invoke-RestMethod -Uri "https://api.github.com/repos/$panelRepo/releases/latest" -Headers @{'User-Agent'='Codex-LAN-release-check'} -TimeoutSec 30
    $asset = @($latest.assets | Where-Object { $_.name -ceq 'management.html' })
    if ($latest.tag_name -notmatch '^v\d+\.\d+\.\d+$' -or $asset.Count -ne 1 -or
        $asset[0].digest -notmatch '^sha256:[a-f0-9]{64}$') { throw (Get-CodexLanBuildText '上游发布信息不完整，未改动本地文件。' 'Incomplete upstream release data. No files were changed.') }
    $newVersion = $latest.tag_name.Substring(1)
    $digest = $asset[0].digest.Substring(7)
    if ($panelVersion -eq $newVersion -and $digest -ne $panelHash) { throw (Get-CodexLanBuildText '同一版本的上游校验值已变更，请人工核实。' 'The checksum for this release has changed. Verify it before continuing.') }
    [pscustomobject]@{
        Component='CPAMC'; Bundled=$panelVersion; Stable=$newVersion
        UpdateAvailable=([version]$newVersion -gt [version]$panelVersion)
        SHA256=$digest; Release="https://github.com/$panelRepo/releases/tag/v$newVersion"
    }
    return
}

function Get-PinnedComponent([string]$Name,[string]$Url,[string]$Expected) {
    $file = Join-Path $vendor $Name
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) {
        if ($Offline) {throw (Get-CodexLanBuildText "离线缓存缺少 $Name" "Missing offline dependency $Name")}
        Write-Host (Get-CodexLanBuildText "下载 $Name" "Downloading $Name")
        $download = "$file.$([guid]::NewGuid().ToString('N')).tmp"
        Invoke-WebRequest -Uri $Url -OutFile $download -UseBasicParsing -TimeoutSec 180
        if ((Get-FileHash -LiteralPath $download).Hash -ne $Expected) {throw (Get-CodexLanBuildText "$Name 下载校验失败" "Download verification failed for $Name")}
        [IO.File]::Move($download, $file)
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $Expected) {throw (Get-CodexLanBuildText "$Name 缓存校验失败" "Cache verification failed for $Name")}
    return $file
}

& (Join-Path $PSScriptRoot 'build.ps1')
$client = Join-Path $stage 'Client'
$server = Join-Path $stage 'Host'
foreach ($d in @($vendor,$output,$client,$server,"$server\core","$server\usage","$server\licenses")) {
    New-Item -Path $d -ItemType Directory -Force | Out-Null
}
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$core = Get-PinnedComponent 'CLIProxyAPI_8.0.17_windows_amd64.zip' 'https://github.com/router-for-me/CLIProxyAPI/releases/download/v8.0.17/CLIProxyAPI_8.0.17_windows_amd64.zip' 'fbac0be6fd4ac72e0df91c5fd9eac39246d0d8e356d1d624b2603bdf5859dea0'
$panel = Get-PinnedComponent "management-v$panelVersion.html" "https://github.com/$panelRepo/releases/download/v$panelVersion/management.html" $panelHash
$python = Get-PinnedComponent 'python-3.14.11-embed-amd64.zip' 'https://www.python.org/ftp/python/3.14.11/python-3.14.11-embed-amd64.zip' '52b9775fe08eb7344068fb2ea161482cd78fdccbbe921603271cd60aaaec5964'

# Create a new staging tree for each build. Never package a project or an installed instance recursively.
Copy-Item -LiteralPath "$PSScriptRoot\out\CodexLanSwitcher.exe","$PSScriptRoot\src\START-HERE.txt" -Destination $client
Copy-Item -LiteralPath "$PSScriptRoot\out\StartHost.exe" -Destination $server
foreach ($f in 'host.py','gateway.py','winports.py','Host.cmd','START-HERE.txt') {
    Copy-Item -LiteralPath "$PSScriptRoot\host\$f" -Destination $server
}
foreach ($f in 'server.py','app.js','index.html','style.css') {
    Copy-Item -LiteralPath "$PSScriptRoot\host\usage\$f" -Destination "$server\usage"
}
foreach ($f in 'CLIProxyAPI.txt','Management-Center.txt','Python.txt') {
    Copy-Item -LiteralPath "$PSScriptRoot\licenses\$f" -Destination "$server\licenses"
}
[IO.Compression.ZipFile]::ExtractToDirectory($python,"$server\runtime")
$archive = [IO.Compression.ZipFile]::OpenRead($core)
try {
    [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry('cli-proxy-api.exe'),"$server\core\cli-proxy-api.exe")
} finally {$archive.Dispose()}
Copy-Item -LiteralPath $panel -Destination "$server\core\management.html"
& "$server\runtime\python.exe" -I -B "$server\host.py" --home "$stage\scratch" check
if ($LASTEXITCODE) {throw (Get-CodexLanBuildText '主机组件检查失败' 'Host component checks failed.')}
$pins = @{}
$lines = foreach ($role in 'Client','Host') {
    $leaf = "CodexLan$role-v$version-win-x64.zip"
    $zip = Join-Path $stage $leaf
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $stage $role),$zip)
    Copy-Item -LiteralPath $zip -Destination $output -Force
    $hash = (Get-FileHash -LiteralPath (Join-Path $output $leaf)).Hash.ToLowerInvariant()
    $pins[$role] = $hash
    "$hash  $leaf"
}
# Local rebuilds have their own archive hashes. Keep the tracked release installer unchanged.
$installer = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Install-CodexLan.ps1'))
foreach ($role in 'Client','Host') {
    $pattern = "(?m)^    $role +\= '[a-f0-9]{64}'"
    $edition = "    " + $role.PadRight(7) + "= '" + $pins[$role] + "'"
    if ($installer -notmatch $pattern) { throw (Get-CodexLanBuildText "安装脚本缺少 $role 校验值" "Missing installer checksum for $role") }
    $installer = $installer -replace $pattern,$edition
}
$installerFile = Join-Path $output 'Install-CodexLan.ps1'
[IO.File]::WriteAllText($installerFile,($installer -replace "\r?\n",[Environment]::NewLine),[Text.UTF8Encoding]::new($true))
$lines += (Get-FileHash -LiteralPath $installerFile).Hash.ToLowerInvariant() + '  Install-CodexLan.ps1'
[IO.File]::WriteAllLines("$output\SHA256SUMS.txt",[string[]]$lines,[Text.Encoding]::ASCII)
$lines


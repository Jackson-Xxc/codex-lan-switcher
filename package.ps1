[CmdletBinding()]
param([switch]$Offline)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$version = '2.8.1'
$vendor = Join-Path $PSScriptRoot 'out\vendor'
$output = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $PSScriptRoot ('out\stage-' + [guid]::NewGuid().ToString('N'))

function Get-PinnedComponent([string]$Name,[string]$Url,[string]$Expected) {
    $file = Join-Path $vendor $Name
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) {
        if ($Offline) {throw "离线缓存缺少 $Name"}
        Write-Host "下载 $Name"
        $download = "$file.$([guid]::NewGuid().ToString('N')).tmp"
        Invoke-WebRequest -Uri $Url -OutFile $download -UseBasicParsing -TimeoutSec 180
        if ((Get-FileHash -LiteralPath $download).Hash -ne $Expected) {throw "$Name 下载校验失败"}
        [IO.File]::Move($download, $file)
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $Expected) {throw "$Name 缓存校验失败"}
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
$panel = Get-PinnedComponent 'management.html' 'https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/download/v1.25.4/management.html' 'f2ca1f47e672b81add5b91103b2b59c757742f8ccec5010bb51e98e12b1eed65'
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
if ($LASTEXITCODE) {throw '主机组件检查失败'}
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
    if ($installer -notmatch $pattern) { throw "安装脚本缺少 $role 校验值" }
    $installer = $installer -replace $pattern,$edition
}
$installerFile = Join-Path $output 'Install-CodexLan.ps1'
[IO.File]::WriteAllText($installerFile,($installer -replace "\r?\n",[Environment]::NewLine),[Text.UTF8Encoding]::new($true))
$lines += (Get-FileHash -LiteralPath $installerFile).Hash.ToLowerInvariant() + '  Install-CodexLan.ps1'
[IO.File]::WriteAllLines("$output\SHA256SUMS.txt",[string[]]$lines,[Text.Encoding]::ASCII)
$lines


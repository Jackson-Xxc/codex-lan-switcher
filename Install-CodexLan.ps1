#requires -Version 5.1
<#
.SYNOPSIS
  获取并校验项目仓库固定版本的客户端或主机包。无需管理员权限。
.EXAMPLE
  .\Install-CodexLan.ps1 -Role Host
.EXAMPLE
  .\Install-CodexLan.ps1 -Role Client -ConnectionFile "D:\Private\codex-lan.json"
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Client','Host')][string]$Role,
    [string]$ConnectionFile,
    [switch]$Probe,
    [switch]$NoGui,
    [switch]$StageOnly,
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'Programs\CodexLanSwitcher'),
    [string]$PackageDirectory,
    [string]$HostDataDirectory
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($env:OS -ne 'Windows_NT' -or ![Environment]::Is64BitOperatingSystem) { throw '请使用 Windows x64。' }
if ($Role -eq 'Host' -and ($ConnectionFile -or $Probe)) {throw '连接文件和连接检测只适用于客户端。'}
if ($HostDataDirectory -and ($Role -ne 'Host' -or !$NoGui)) {throw '自定义实例目录只适用于 -Role Host -NoGui。'}
if ($Probe -and (!$ConnectionFile -or $StageOnly)) {throw '检测需要显式提供连接文件，不能与 StageOnly 同时使用。'}
if ($Role -eq 'Host') {$Role='Host'} else {$Role='Client'}
$version = '2.8.1'
$checksums = @{
    Client = 'f36d689556db9ecc1d5e67156f7cbf5325aa8605fcf9afed8d0c2624dfb40e0c'
    Host   = '61fdd1e72b43a8210e94a901e74ef707a245157cb11cd75125321196895d2f37'
}
$name = "CodexLan$Role-v$version-win-x64.zip"
$source = "https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v$version/$name"
$base = [IO.Path]::GetFullPath($InstallRoot)
if ($base.StartsWith('\\')) {throw '请选择本地安装目录。'}
$parent = [IO.Path]::GetFullPath((Join-Path $base $version))
[IO.Directory]::CreateDirectory($parent) | Out-Null
if ((Get-Item -LiteralPath $parent -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw '版本目录不可为链接。'}
$target = Join-Path $parent $Role
$id = [guid]::NewGuid().ToString('N')
$work = Join-Path $parent ('.install-' + $id)
$stage = Join-Path $work 'verified'
$archive = Join-Path $work $name
New-Item -Path $work -ItemType Directory | Out-Null
try {
    if ($PackageDirectory) {
        Copy-Item -LiteralPath (Join-Path $PackageDirectory $name) -Destination $archive
    } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $archive
    } else {
        Write-Host "正在下载 $name"
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri $source -OutFile $archive -UseBasicParsing -TimeoutSec 180
    }
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $checksums[$Role]) {
        throw 'SHA-256 校验失败，未解压或启动。请重新获取同版本安装脚本和安装包。'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($archive,$stage)
    if (Test-Path -LiteralPath $target) {
        # Never patch an installation in place or execute a mixed directory.
        if ((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw '安装目录不可为链接。'}
        $expected = @(Get-ChildItem -LiteralPath $stage -File -Recurse -Force)
        $actual = @(Get-ChildItem -LiteralPath $target -Recurse -Force)
        $different = @($actual | Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count -gt 0
        $different = $different -or (@($actual | Where-Object {!$_.PSIsContainer}).Count -ne $expected.Count)
        foreach ($file in $expected) {
            if ($different) {break}
            $oldPath = Join-Path $target $file.FullName.Substring($stage.Length+1)
            if (!(Test-Path -LiteralPath $oldPath -PathType Leaf) -or
                ((Get-FileHash -LiteralPath $oldPath).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash)) {
                $different = $true
            }
        }
        if ($different) {throw '已存在的安装目录内容不一致，已保留原文件。请用 -InstallRoot 选择新目录。'}
    } else {
        if ([IO.Path]::GetDirectoryName($target) -ne $parent -or [IO.Path]::GetDirectoryName($stage) -ne $work) {
            throw '安装目录校验失败。'
        }
        [IO.Directory]::Move($stage,$target)
    }
} finally {
    if ((Test-Path -LiteralPath $work -PathType Container) -and
        ([IO.Path]::GetFullPath($work) -eq (Join-Path $parent ('.install-' + $id))) -and
        ([IO.Path]::GetDirectoryName($work) -eq $parent) -and
        !((Get-Item -LiteralPath $work -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $work -Force -Recurse
    }
}
$exe = if ($Role -eq 'Host') { Join-Path $target 'StartHost.exe' } else { Join-Path $target 'CodexLanSwitcher.exe' }
Write-Output "SHA-256 已匹配。$Role $version 已就绪。$exe"
if ($StageOnly) { return }

if ($Role -eq 'Host') {
    if ($NoGui) {
        $options = @('-I','-B',"$target\host.py")
        if ($HostDataDirectory) { $options += @('--home',[IO.Path]::GetFullPath($HostDataDirectory)) }
        $raw = & "$target\runtime\python.exe" @options 'start'
        if (!$raw) { throw '主机程序未返回状态。' }
        $status = $raw | ConvertFrom-Json
        if (!$status.ok) {throw $status.error}
        Write-Output ("运行中 {0} | 中转 127.0.0.1:{1} | 统计 127.0.0.1:{2} | 采集 {3} | 可用模型 {4}" -f
            $status.running,$status.relay,$status.dashboard,$status.usage,$status.models)
        if (!$status.api -or !$status.usage) { throw '服务已启动但健康检查未通过。请打开主机控制台检查。' }
        if (!$status.models) {Write-Output '还没有可用模型。请在 StartHost.exe 中打开管理面板，由本人完成授权后刷新。'}
    } else {
        Start-Process -FilePath $exe -WorkingDirectory $target
    }
    return
}
if ($ConnectionFile) {
    if ($ConnectionFile.StartsWith('\\')) {throw '请先将连接文件保存在本机。'}
    $resolved = (Resolve-Path -LiteralPath $ConnectionFile).ProviderPath
    if ($resolved.StartsWith('\\') -or $resolved.Contains('"')) {throw '请选择本地连接文件。'}
    $quoted = '"' + $resolved + '"'
    $mode = if ($Probe) {'--probe-connection'} else {'--check-connection'}
    $test = Start-Process -FilePath $exe -WorkingDirectory $target -ArgumentList @($mode,$quoted) -WindowStyle Hidden -Wait -PassThru
    switch ($test.ExitCode) {
        0  { if($Probe){ Write-Output '中转已返回模型列表。未发起推理。' }else{ Write-Output '连接文件格式有效。未发起网络请求。' } }
        41 { throw '连接文件无效，请重新导出。' }
        42 { throw '无法连接主机，请检查网卡、端口和防火墙。' }
        43 { throw '密钥无效，请向管理员重新获取连接文件。' }
        44 { throw '中转返回异常状态，请检查服务。' }
        45 { throw '模型列表为空或格式错误，请确认账号授权和模型配置。' }
        default { throw "客户端检查失败，退出码 $($test.ExitCode)" }
    }
    if (!$NoGui) {Start-Process -FilePath $exe -WorkingDirectory $target -ArgumentList @('--connect',$quoted)}
} elseif (!$NoGui) {
    Start-Process -FilePath $exe -WorkingDirectory $target
}
Write-Output '尚未更改 Codex 配置。请在切换器中核对地址并确认切换。'


#requires -Version 5.1
<#
.SYNOPSIS
  获取并校验本版客户端或主机包。无需管理员权限。
  Download and verify the Windows client or host without administrator access.
.PARAMETER Language
  Auto follows your saved language or Windows. Use zh or en for this run.
  Auto 沿用已保存的语言或 Windows 显示语言。可用 zh 或 en 为本次运行指定语言。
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
    [ValidateSet("Auto","zh","en")][string]$Language="Auto",
    [string]$HostDataDirectory
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$uiLanguage = $Language.ToLowerInvariant()
if ($uiLanguage -eq 'auto') {
    $uiLanguage = $env:CODEX_LAN_LANGUAGE
    if ($uiLanguage -notin @('en','zh')) {
        $preference = Join-Path $env:LOCALAPPDATA 'CodexLanSwitcher\language.txt'
        if (Test-Path -LiteralPath $preference -PathType Leaf) {
            try { $uiLanguage = [IO.File]::ReadAllText($preference).Trim() } catch { $uiLanguage = $null }
        }
    }
    if ($uiLanguage -notin @('en','zh')) {
        $uiLanguage = if ((Get-UICulture).TwoLetterISOLanguageName -eq 'zh') { 'zh' } else { 'en' }
    }
}
function Get-CodexLanMessage([string]$Zh,[string]$En) {
    if ($uiLanguage -eq 'zh') {return $Zh}
    return $En
}

if ($env:OS -ne 'Windows_NT' -or ![Environment]::Is64BitOperatingSystem) { throw (Get-CodexLanMessage '请使用 Windows x64。' 'Windows x64 is required.') }
if ($Role -eq 'Host' -and ($ConnectionFile -or $Probe)) {throw (Get-CodexLanMessage '连接文件和连接检测只适用于客户端。' 'Connection files and probes are available for the client only.')}
if ($HostDataDirectory -and ($Role -ne 'Host' -or !$NoGui)) {throw (Get-CodexLanMessage '自定义实例目录只适用于 -Role Host -NoGui。' 'A custom data directory requires -Role Host -NoGui.')}
if ($Probe -and (!$ConnectionFile -or $StageOnly)) {throw (Get-CodexLanMessage '检测需要显式提供连接文件，不能与 StageOnly 同时使用。' '-Probe requires a connection file and cannot be combined with -StageOnly.')}
if ($Role -eq 'Host') {$Role='Host'} else {$Role='Client'}
$version = '2.8.2'
$checksums = @{
    Client = '46a54c4ab9dbc30ed42d0dd7329a801cf77ef58fcfa9a85dfea5bf821ddc0073'
    Host   = '7398a9a7a9d10e66610c3c8e2d8ec37798f5ddd2cb680c08ce042c56eb1592db'
}
$name = "CodexLan$Role-v$version-win-x64.zip"
$source = "https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v$version/$name"
$base = [IO.Path]::GetFullPath($InstallRoot)
if ($base.StartsWith('\\')) {throw (Get-CodexLanMessage '请选择本地安装目录。' 'Select a local installation folder.')}
$parent = [IO.Path]::GetFullPath((Join-Path $base $version))
[IO.Directory]::CreateDirectory($parent) | Out-Null
if ((Get-Item -LiteralPath $parent -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw (Get-CodexLanMessage '版本目录不可为链接。' 'The version folder must not be a link.')}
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
        Write-Host (Get-CodexLanMessage "正在下载 $name" "Downloading $name")
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri $source -OutFile $archive -UseBasicParsing -TimeoutSec 180
    }
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $checksums[$Role]) {
        throw (Get-CodexLanMessage 'SHA-256 校验失败，未解压或启动。请重新获取同版本安装脚本和安装包。' 'SHA-256 mismatch. Nothing was extracted or started. Download the script and ZIP for the same release.')
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($archive,$stage)
    if (Test-Path -LiteralPath $target) {
        # Never patch an installation in place or execute a mixed directory.
        if ((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw (Get-CodexLanMessage '安装目录不可为链接。' 'The installation folder must not be a link.')}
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
        if ($different) {throw (Get-CodexLanMessage '已存在的安装目录内容不一致，已保留原文件。请用 -InstallRoot 选择新目录。' 'The existing installation differs. Files were left intact. Choose another folder with -InstallRoot.')}
    } else {
        if ([IO.Path]::GetDirectoryName($target) -ne $parent -or [IO.Path]::GetDirectoryName($stage) -ne $work) {
            throw (Get-CodexLanMessage '安装目录校验失败。' 'Installation path verification failed.')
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
Write-Output (Get-CodexLanMessage "SHA-256 已匹配。$Role $version 已就绪。$exe" "SHA-256 verified. $Role $version is ready. $exe")
if ($StageOnly) { return }

$oldLanguage = $env:CODEX_LAN_LANGUAGE
try {
    if ($Language -ne 'Auto') { $env:CODEX_LAN_LANGUAGE = $uiLanguage }
    if ($Role -eq 'Host') {
        if ($NoGui) {
            $options = @('-I','-B',"$target\host.py")
            if ($HostDataDirectory) { $options += @('--home',[IO.Path]::GetFullPath($HostDataDirectory)) }
            $raw = & "$target\runtime\python.exe" @options 'start'
            if (!$raw) { throw (Get-CodexLanMessage '主机程序未返回状态。' 'No status received from the host.') }
            $status = $raw | ConvertFrom-Json
            if (!$status.ok) {throw $status.error}
            Write-Output ((Get-CodexLanMessage "运行中 {0} | 中转 127.0.0.1:{1} | 统计 127.0.0.1:{2} | 采集 {3} | 可用模型 {4}" "Running {0} | Relay 127.0.0.1:{1} | Usage 127.0.0.1:{2} | Collecting {3} | Models {4}") -f
                $status.running,$status.relay,$status.dashboard,$status.usage,$status.models)
            if ($status.version -and [version]$status.version -lt [version]$version) {
                Write-Warning (Get-CodexLanMessage "当前仍在运行主机 v$($status.version)。已保留旧服务，请在请求结束后手动停止主机并从新版目录启动。" "Host v$($status.version) is still running. It was left in place. Wait for active requests to finish, then stop the host and launch from the new folder.")
            } elseif ($status.panel_version) {
                Write-Output (Get-CodexLanMessage "管理面板 CPAMC v$($status.panel_version)" "Admin panel CPAMC v$($status.panel_version)")
            }
            if (!$status.api -or !$status.usage) { throw (Get-CodexLanMessage '服务已启动但健康检查未通过。请打开主机控制台检查。' 'The host started but a health check failed. Inspect the host console.') }
            if (!$status.models) {Write-Output (Get-CodexLanMessage '还没有可用模型。请在 StartHost.exe 中打开管理面板，由本人完成授权后刷新。' 'No models are available yet. Open the admin panel from StartHost.exe, authorize your account, then refresh.')}
        } else {
            Start-Process -FilePath $exe -WorkingDirectory $target
        }
        return
    }
    if ($ConnectionFile) {
        if ($ConnectionFile.StartsWith('\\')) {throw (Get-CodexLanMessage '请先将连接文件保存在本机。' 'Save the connection file on this PC first.')}
        $resolved = (Resolve-Path -LiteralPath $ConnectionFile).ProviderPath
        if ($resolved.StartsWith('\\') -or $resolved.Contains('"')) {throw (Get-CodexLanMessage '请选择本地连接文件。' 'Select a local connection file.')}
        $quoted = '"' + $resolved + '"'
        $mode = if ($Probe) {'--probe-connection'} else {'--check-connection'}
        $test = Start-Process -FilePath $exe -WorkingDirectory $target -ArgumentList @($mode,$quoted) -WindowStyle Hidden -Wait -PassThru
        switch ($test.ExitCode) {
            0  { if($Probe){ Write-Output (Get-CodexLanMessage '中转已返回模型列表。未发起推理。' 'Model list received. No inference was requested.') }else{ Write-Output (Get-CodexLanMessage '连接文件格式有效。未发起网络请求。' 'Connection file validated locally. No network requests were sent.') } }
            41 { throw (Get-CodexLanMessage '连接文件无效，请重新导出。' 'Invalid connection file. Export a new one.') }
            42 { throw (Get-CodexLanMessage '无法连接主机，请检查网卡、端口和防火墙。' 'Cannot reach the host. Check the adapter, port and firewall.') }
            43 { throw (Get-CodexLanMessage '密钥无效，请核对客户端密钥或重新导出连接文件。' 'Invalid client key. Check the key or export a new connection file.') }
            44 { throw (Get-CodexLanMessage '中转返回异常状态，请检查服务。' 'Unexpected relay response. Check the service.') }
            45 { throw (Get-CodexLanMessage '模型列表为空或格式错误，请确认账号授权和模型配置。' 'Missing or invalid model list. Check authorization and model settings.') }
            default { throw (Get-CodexLanMessage "客户端检查失败，退出码 $($test.ExitCode)" "Client check failed with exit code $($test.ExitCode)") }
        }
        if (!$NoGui) {Start-Process -FilePath $exe -WorkingDirectory $target -ArgumentList @('--connect',$quoted)}
    } elseif (!$NoGui) {
        Start-Process -FilePath $exe -WorkingDirectory $target
    }
    Write-Output (Get-CodexLanMessage '尚未更改 Codex 配置。请在切换器中核对地址并确认切换。' 'Codex settings are unchanged. Check the URL and confirm in the switcher.')

} finally {
    if ($Language -ne 'Auto') { $env:CODEX_LAN_LANGUAGE = $oldLanguage }
}

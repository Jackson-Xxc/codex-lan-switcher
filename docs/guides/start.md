# 从零搭建，或接入已有中转

[返回首页](../../README.md) · [English](../en/guides/start.md) · [交互式教程](https://jackson-xxc.github.io/codex-lan-switcher/) · [发布包](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2) · [使用原理](architecture.md) · [排查与恢复](troubleshooting.md)

适用 Windows 10 / 11 x64，需要 .NET Framework 4.8。客户端需要已安装并能启动的 Codex 桌面版。命令检测主要针对 Microsoft Store 版。主机包内含运行环境，在主机上只做中转时无需安装 Codex。

| 你要做的事 | 下载 | 打开 |
| --- | --- | --- |
| 连接到已有中转站 | [客户端 ZIP](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/CodexLanClient-v2.8.2-win-x64.zip) | `CodexLanSwitcher.exe` |
| 搭建中转站、管理授权和查看用量 | [主机 ZIP](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/CodexLanHost-v2.8.2-win-x64.zip) | `StartHost.exe` |
| 在同一台电脑测试两端 | 分别解压上面两个 ZIP | 先开主机，导出本机连接 |

这是独立社区工具。请遵守上游服务的授权和使用条款，以及设备适用的管理策略。安装包没有附带模型账号、访问授权、额度或用户数据。

## 切换语言

- **切换器与主机控制台**　点右上角的 **English** 或 **简体中文**。第一次跟随 Windows 显示语言，中文系统默认中文，其他语言默认英文。两端共享下次启动所用的选择。当前的连接输入、账号和服务状态不会因切换语言而改变。
- **用量统计**　从控制台打开时跟随控制台语言。也可在统计页右上角切换。直接访问时优先使用浏览器保存的选择，其次使用浏览器语言。
- **CPAMC 管理面板**　用右上角的地球图标单独选择语言。无需更改中转或账号设置。
- **安装脚本**　默认 `-Language Auto`。`-Language zh` 或 `-Language en` 只指定本次启动所用的语言。

## 让 Codex 帮忙

在目标电脑的 Codex 中粘贴 [客户端指令](../commands/client.txt) 或 [主机指令](../commands/host.txt)。[在线指南](https://jackson-xxc.github.io/codex-lan-switcher/#setup) 可直接复制。指令会要求 Codex 检查已有安装、下载固定版本、核对 SHA-256，再用当前用户权限运行。主机授权、局域网开放与客户端切换由使用者确认。

如果当前会话已无法执行命令，直接使用下面的解压步骤。

## 客户端接入

![切换器首页，示例地址不提供服务](../media/switcher.png)

1. 完整解压客户端 ZIP，打开 `CodexLanSwitcher.exe`。
2. 选择一种方式填写连接信息，再核对主机地址和端口。
   - **导入文件**。点击 **导入连接文件**，选择可信主机导出的 `codex-local.json`（本机）或 `codex-lan.json`（局域网）。导入只会预填信息。文件含密钥，请保存在个人目录，勿上传或公开分享。
   - **手动填写**。在「中转地址」输入以 `/v1` 结尾的地址，在「中转密钥」输入客户端密钥。请勿填写主机管理密码。
3. 保存工作，等正在执行的任务结束，再点 **使用局域网中转**。它会自动测试本机命令。若检测到 Windows 1920 且对照测试通过，可以点 **一键修复并切换**，也可以只切换或取消。
4. 确认后，客户端先取回模型目录。通过后才会关闭并重新打开 Codex，无法正常退出时可能结束匹配到的桌面应用残留进程。请勿在重要任务执行中切换。
5. 新建对话。检查模型选择器，并让 Codex 运行 `Get-Location` 验证命令。真实对话和生图会消耗上游资源，若只需要验证连接，请使用下方 `-Probe`。
6. 需要用回个人账号时，先保存工作，再点 **切换至个人账号**。切换器恢复账号快照，保留中转定义、已保存的客户端密钥和本工具管理的 MXC 偏好。它不替你登录个人账号。

> 另一台设备上填写 `127.0.0.1` 会连接那台设备自己。给其他电脑使用时请选择「导出局域网连接」。如果更换了主机地址，请重新导入连接文件。

## 主机部署

![主机控制台，图中地址和模型数量仅为演示](../media/host.png)

1. 完整解压主机 ZIP，双击 **StartHost.exe**。首次启动生成随机凭据、单独的数据目录和空统计库。默认只监听回环地址。首次启动遇到端口占用时，程序会尝试其他端口，请以控制台显示的数字为准。
2. 点击 **复制管理密码**，打开 **管理面板**，核对访问地址是本机中转端口，在「管理密钥」栏粘贴并登录 [CPAMC 仪表盘](../media/cpamc.png)。使用后清空剪贴板。不要把管理密码给客户端，不建议使用共享电脑或云同步剪贴板。
3. 选择 **OAuth 登录 → Codex**，点击卡片右侧的 **＋**。由账号持有人在授权页面完成确认。若使用已有的兼容 API，可在「AI 提供商」配置有权使用的接口，确认它支持所需模型与 Responses 协议。
4. 回到主机控制台点击 **刷新状态**。看到可用模型数量后再接入设备。空账号池也能打开用量统计。
5. 点击 **用量统计** 查看采集状态。账号额度查询默认关闭。确实需要每 5 分钟查询账号额度时，点击 **开启额度查询** 并确认。查询依赖上游支持。

### 主机端的两个面板

| 入口 | 用途 |
| --- | --- |
| [管理面板 · CPAMC](../media/cpamc.png) | 查看请求成功率、模型数量和日志，配置提供商及账号授权。首次打开若显示「暂无请求」，表示当前没有请求记录。 |
| [用量统计](../media/usage.png) | 按设备 IP、模型和日期查看 Token 用量与采集覆盖率，导出 CSV。 |

管理面板由 Router-For.ME 的开源项目 [CLI Proxy API Management Center（CPAMC）](https://github.com/router-for-me/Cli-Proxy-API-Management-Center) 提供。当前内置 [v1.29.9](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/tag/v1.29.9)。仪表盘上显示的 `v8.0.17` 是 CLIProxyAPI 的版本。面板版本可在主机控制台的「本机服务」区域或 `Host.cmd status` 的 `panel_version` 中查看。

两个入口都在 `StartHost.exe` 中。客户端无需登录管理面板。下图为独立测试主机的授权页面。

![配套管理面板中的 OAuth 登录页，截图来自独立空实例](../media/management.png)

### 同一台电脑

点 **导出本机连接**。在同机的切换器里导入 `codex-local.json`。它包含本机客户端密钥，不适合转发给其他设备。

### 其他获授权的设备

1. 在「设备接入」选择可信网络的私有 IPv4 地址。多网卡或 VPN 环境请看清楚地址。点击 **开启局域网** 并确认。
2. 客户端使用所选 IP 和中转端口。网关只转发支持的模型与推理接口，管理和统计仍在主机本地。程序不会创建防火墙规则。只按需允许指定可信设备访问该端口，不要开放统计端口。
3. 点击 **导出局域网连接**。选一个新的本地文件名，通过安全渠道交给获授权的使用者。所有使用同一个局域网密钥的设备共享权限。密钥泄露时点 **重置局域网密钥**，再重新导出和分发。正在进行的请求可能继续。
4. 关闭控制台窗口后服务继续运行。点击 **停止主机** 才会终止本实例的后台进程。停止后再次启动默认只在本机服务。Windows 重启后请手动启动主机，需要局域网时再明确开启。

> 内置局域网入口使用 HTTP，传输未加密。限受控网络，勿映射到公网。网络不可信时请使用加密隧道或配置好 HTTPS 的中转地址。详见 [OWASP 传输层安全说明](https://cheatsheetseries.owasp.org/cheatsheets/Transport_Layer_Security_Cheat_Sheet.html)。

## 升级主机与管理面板

后续跟随 CPAMC 上游稳定版更新，通过兼容性验证后随新版主机包发布。已安装的主机不会自动替换面板。

1. 从 [v2.8.2 发布页](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2) 下载主机包并核对校验值。解压到新目录，或用 `.\Install-CodexLan.ps1 -Role Host -StageOnly` 只准备文件。
2. 旧服务运行时，打开新控制台仍会连到旧服务。等请求结束后，在旧控制台点 **停止主机**。仅关闭窗口不会停止服务。
3. [私密备份主机数据](troubleshooting.md#备份更新和停用)。以同一 Windows 用户从新目录运行 `StartHost.exe`。默认实例沿用端口、配置、密钥、授权与用量记录。使用自定义数据目录的命令行实例需继续指定原来的 `--home`。
4. 刷新状态，核对主机 `2.8.2`、面板 `1.29.9`、可用模型与统计状态。需要局域网时请重新选择可信网卡并开启。不要手动混用不同版本的程序文件。

## 可选的安装脚本

从同一 [Release](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2) 获取 `Install-CodexLan.ps1` 和 `SHA256SUMS.txt`。下列命令假设当前目录就是下载目录。可将对应 ZIP 放在脚本旁边离线使用，否则脚本会从该版本发布页下载。先检查脚本内容，并核对哈希。

```powershell
$expected = 'c8cf2f7e64b1263ac40f274c89516de554e619a5c98fb29b6cf277ca70488ad6'
if ((Get-FileHash -LiteralPath .\Install-CodexLan.ps1).Hash -ne $expected) { throw '脚本校验失败' }
Get-Content -LiteralPath .\Install-CodexLan.ps1
```

根据任务选择一条命令。系统策略如果限制脚本，请直接解压核对过的 ZIP。

```powershell
# 准备并打开客户端
.\Install-CodexLan.ps1 -Role Client

# 准备并打开主机控制台
.\Install-CodexLan.ps1 -Role Host

# 无界面启动本机主机，打印端口、采集状态和模型数量
.\Install-CodexLan.ps1 -Role Host -NoGui

# 指定本次启动为英文
.\Install-CodexLan.ps1 -Role Client -Language en

# 只安装，不启动
.\Install-CodexLan.ps1 -Role Client -StageOnly

# 本地文件检查，无网络请求
.\Install-CodexLan.ps1 -Role Client -NoGui -ConnectionFile .\codex-lan.json

# 确认目标主机可信后，读取模型列表。不会发起推理
.\Install-CodexLan.ps1 -Role Client -NoGui -ConnectionFile .\codex-lan.json -Probe
```

默认安装位置为 `%LOCALAPPDATA%\Programs\CodexLanSwitcher\2.8.2\Client` 或 `Host`。脚本会校验 ZIP 并比较现有目录，版本相同且内容完全一致时复用。目录里混有其他文件或内容不同会停下，可用 `-InstallRoot` 指定新的本地目录。连接文件请放在安装目录以外。

## 主机命令

在解压后的主机目录运行。命令只操作当前用户的这套实例，服务不注册开机任务。

```powershell
.\Host.cmd check
.\Host.cmd start
.\Host.cmd status
.\Host.cmd local "$env:LOCALAPPDATA\codex-local.json"
.\Host.cmd quota on
.\Host.cmd quota off
.\Host.cmd lan off
.\Host.cmd stop
```

首次部署可用 `.\Host.cmd --relay-port 18317 --stats-port 18318 start` 选择两个空闲端口。既有实例沿用自己的端口。高级用法可在命令前加 `--home "本地新目录"`，以后每次控制这个实例都需要传同一路径。图形控制台只管理默认实例。

开启接入需传入真实且属于本机的私有 IPv4 地址。确认可信网卡后执行 `.\Host.cmd lan <所选IPv4>`。用 `.\Host.cmd export <新文件路径.json>` 导出连接文件。`.\Host.cmd rotate` 会让已分发的局域网密钥失效。

[排查连接、修复 Windows 1920 与安全卸载 →](troubleshooting.md)

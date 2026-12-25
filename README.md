<p align="center"><img src="docs/media/mark.svg" width="74" height="74" alt=""></p>
<h1 align="center">Codex LAN</h1>
<p align="center">简体中文　·　<a href="README.en.md"><strong>English</strong></a></p>
<p align="center"><strong>Windows 局域网中转切换器 · 主机控制台 · 用量统计</strong></p>
<p align="center">在个人账号和局域网中转之间切换。可以连接已有中转站，也可以在自己的电脑上搭建。</p>
<p align="center">
  <a href="https://jackson-xxc.github.io/codex-lan-switcher/"><strong>打开图文首页 ↗</strong></a>　·　
  <a href="https://jackson-xxc.github.io/codex-lan-switcher/#setup">复制给 Codex</a>　·　
  <a href="https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2">下载 v2.8.2</a>
</p>

## 你需要哪个包？

| 使用场景 | Windows x64 下载 | 解压后打开 |
| --- | --- | --- |
| 连接到已有中转站 | **[下载客户端 ZIP](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/CodexLanClient-v2.8.2-win-x64.zip)** | `CodexLanSwitcher.exe` |
| 搭建中转站、管理授权和查看用量 | **[下载主机端 ZIP](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/CodexLanHost-v2.8.2-win-x64.zip)** | `StartHost.exe` |

客户端需要 Codex 桌面版。主机包内置中转程序、CPAMC 管理面板、用量统计和 Python 运行环境。两端都可在同一台电脑上使用。请选择上表中的 ZIP，GitHub 自动生成的 Source code 只包含源码。

[安装脚本](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/Install-CodexLan.ps1) · [SHA-256 校验值](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/SHA256SUMS.txt) · [安装步骤](docs/guides/start.md) · [构建与依赖](docs/guides/development.md)

## 管理面板与语言

主机搭配 Router-For.ME 的开源项目 **[CLI Proxy API Management Center（CPAMC）](https://github.com/router-for-me/Cli-Proxy-API-Management-Center)**，本版内置 [v1.29.9](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/tag/v1.29.9)。[预览仪表盘](docs/media/cpamc.png) · [查看授权界面](docs/media/management.png)

后续跟随 CPAMC 上游稳定版更新，通过兼容性验证后随新版主机包发布。已安装的主机不会自动替换面板。升级时请等请求结束，点 **停止主机**，再从新版目录启动。[查看升级步骤](docs/guides/start.md#升级主机与管理面板)

切换器、主机控制台和用量统计都可在右上角切换 **简体中文 / English**。桌面程序首次启动跟随 Windows 显示语言，之后记住你的选择。CPAMC 用右上角的地球图标切换语言。安装脚本支持 `-Language zh` 和 `-Language en`。

<table>
<tr><th width="50%">切换器</th><th width="50%">中转主机</th></tr>
<tr>
<td valign="top"><a href="docs/media/switcher.png"><img src="docs/media/switcher.png" alt="导入连接文件、切换账号与排查入口" width="100%"></a></td>
<td valign="top"><a href="docs/media/host.png"><img src="docs/media/host.png" alt="主机的本地管理、统计与局域网接入" width="100%"></a></td>
</tr>
</table>

## 把配置交给 Codex

在目标电脑上点下方对应入口，复制完整指令，粘贴进 Codex 对话。指令会要求 Codex 检查现有安装、验证固定版本的脚本和 ZIP，再准备程序。

| 我要做什么 | 一键复制入口 | 纯文字版 |
| --- | --- | --- |
| 连接到已有中转站 | [复制客户端配置指令 →](https://jackson-xxc.github.io/codex-lan-switcher/?role=client#setup) | [查看全文](docs/commands/client.txt) |
| 在本机部署中转与统计后台 | [复制主机部署指令 →](https://jackson-xxc.github.io/codex-lan-switcher/?role=host#setup) | [查看全文](docs/commands/host.txt) |

> [!IMPORTANT]
> 使用连接文件时，只把本地文件路径交给 Codex。没有文件也可以在切换器中手动填写。连接文件含客户端密钥，请勿粘贴内容、发群聊或提交到 Git。主机账号授权、开放局域网和重启客户端都需要本人确认。如果当前会话已经无法执行命令，请按下方步骤直接解压使用。

## 第一次使用

### 连接到已有中转站

1. 解压并打开 `CodexLanSwitcher.exe`。点击 **导入连接文件** 选择可信主机导出的 JSON，或直接填写以 `/v1` 结尾的中转地址和客户端密钥。
2. 核对地址，保存当前工作。点击 **使用局域网中转**，等待本机命令检测。确认后会先验证中转与模型目录，再重启 Codex。
3. 新建会话。需要用回个人账号时，点击 **切换至个人账号**。个人登录凭据不由切换器修改。

### 搭建自己的中转站

1. 双击 **StartHost.exe**。首次启动自动选择未占用的端口、生成独立凭据并初始化空统计库。
2. 点击 **复制管理密码**，再点 **管理面板**，在本机登录 [CPAMC 仪表盘](docs/media/cpamc.png)。进入 [OAuth 登录 → Codex](docs/media/management.png)，点右侧的 **＋**，由账号持有人完成授权。也可以配置兼容 API。回控制台刷新模型数量。
3. 本机测试选择 **导出本机连接**。其他设备接入时，先选择可信网卡，点击 **开启局域网**，再 **导出局域网连接**。
4. 点击 **用量统计**，按设备和模型查看用量。关闭控制台后主机继续运行，要退出请点 **停止主机**。

> [!WARNING]
> 内置局域网入口使用明文 HTTP，仅适合受控网络。不要映射到公网。管理和统计页面默认只绑定主机回环地址。主机数据目录包含账号与密钥，**只分享 Release 安装包**，不要分发已配置的数据目录。

## 用量统计

![中转站用量统计，图中设备、Token 与额度均为虚构的演示数据](docs/media/usage.png)

*图中为演示数据。全新部署的统计库为空。*

- **设备与模型**　按来源 IP 查看 Token、占比和采集覆盖，按模型查看调用、输入和输出。
- **日期与导出**　今天、近 7 天、近 30 天或自定义日期。按北京时间汇总，支持 CSV。
- **账号额度**　默认关闭上游额度查询。按需开启后，数据充足时估算各 IP 的周额度份额。估算不能用作账单。
- **采集边界**　仅统计这个中转实例，不扫描个人 Codex 会话。访问日志与用量事件按请求标识、接口和时间合并。没有明细的请求不按零 Token 处理。

## 自动检测与图片找回

| Windows 1920 | PNG 找回 |
| --- | --- |
| ![模拟 Windows 1920 的可修复分支](docs/media/repair.png) | ![诊断页与本机图片找回](docs/media/diagnostics.png) |
| 切换前运行 `Get-Location`。明确出现启动错误 1920，且系统对照、MXC 和临时偏好复测通过后，才提供「一键修复并切换」。修复后再测，失败时检查备份并尝试撤回偏好。 | 中转模式注册 `lan_images` 工具。成功生成的 PNG 保存到 `CODEX_HOME\generated_images\LAN`。排查页也能检查所选近期会话里的图片。预览不等于原图。 |

## 深入了解

| 文档 | 可以找到什么 |
| --- | --- |
| [安装、授权与设备接入](docs/guides/start.md) | 首次使用、安装脚本、主机命令、本机和跨设备接入 |
| [工作原理与数据流](docs/guides/architecture.md) | 网关和密钥隔离、配置快照、1920 判定、MCP 生图和用量计算 |
| [排查、恢复与卸载](docs/guides/troubleshooting.md) | 端口冲突、401、空模型、统计缺失、配置文件和备份 |
| [源码构建与验证](docs/guides/development.md) | 项目结构、上游固定版本、许可与离线测试 |

独立社区工具，与 OpenAI 无官方隶属关系。请只接入获授权的设备与上游服务，并遵守相应条款。项目不包含账号或免费额度。主机依赖 [CLIProxyAPI](https://github.com/router-for-me/CLIProxyAPI)、[Management Center](https://github.com/router-for-me/Cli-Proxy-API-Management-Center) 和 [Python](https://www.python.org/)，详见 [第三方许可](licenses/)。

# 构建与验证

[首页](../../README.md) · [English](../en/guides/development.md) · [工作原理](architecture.md) · [排查与恢复](troubleshooting.md)

## 从源码构建

使用 Windows x64、Windows PowerShell 5.1 或 PowerShell 7、.NET Framework 4.8 的 `csc.exe`。在项目根目录执行。

```powershell
# 编译两端程序与生图工具，运行配置自检
.\build.ps1

# 重新编译，打包两个 ZIP、配套安装脚本与 SHA256SUMS.txt
.\package.ps1
```

`package.ps1` 下载下表列出的固定组件，校验后放进 `out\vendor`。缓存齐全时可用 `.\package.ps1 -Offline`。只打包明确列出的项目文件与已验证的上游组件。结果在 `dist`。重编译的 ZIP 校验值通常与发布包不同，请将同一次构建的安装脚本与 ZIP 放在一起使用。根目录的安装脚本固定了 GitHub 发布包的哈希。

| 组件 | 固定版本 | 用途 | 许可 |
| --- | --- | --- | --- |
| CLIProxyAPI | [8.0.17，Windows amd64](https://github.com/router-for-me/CLIProxyAPI/releases/tag/v8.0.17) | 模型路由、账号和管理接口 | [MIT](../../licenses/CLIProxyAPI.txt) |
| [CLI Proxy API Management Center（CPAMC）](https://github.com/router-for-me/Cli-Proxy-API-Management-Center) | [1.29.9](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/tag/v1.29.9) | 本机管理页面 | [MIT](../../licenses/Management-Center.txt) |
| Python | [3.14.11，Windows 嵌入包 x64](https://www.python.org/downloads/release/python-31411/) | 主机运行环境 | [Python 与随附组件许可](../../licenses/Python.txt) |

主机 ZIP 附带上述许可。上游程序和面板保持原始文件内容。客户端包仅含切换器与入门说明。项目独立维护，与上游团队及 OpenAI 无官方隶属关系。

## 跟随 CPAMC 更新

后续跟随 CPAMC 上游稳定版更新，通过兼容性验证后随新版主机包发布。已安装的主机不会自动替换面板。维护者在发版前运行以下命令，检查 [CPAMC 最新稳定版](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/latest)。

```powershell
.\package.ps1 -CheckPanelUpdate
```

此命令只比较上游版本和 `management.html` 的 SHA-256，不下载或替换正在运行的组件。当前内置 `v1.29.9`，面板 SHA-256 为 `63930daf9177d0796772922d5192db6db75cada7b6415b529a4a21c0fb5e675a`。

1. 有新版时先检查上游发布说明、文件摘要及许可，再更新 `host/host.py` 中的 `PANEL_VERSION` 与 `PANEL_SHA`。版本相同但校验值发生变化时先核实来源。
2. 打包脚本按版本缓存 `out\vendor\management-v<版本>.html`。打包和启动使用相同校验值，主机只提供核验后的原始页面。
3. 用空实例核对中英文登录、仪表盘、OAuth 登录、路由与统计，验证旧版升级时的账号目录、端口与统计库。通过后发布新版主机包与对应校验值。

## 运行测试

在完成打包后执行。开发机需有 Python 3.11 或更新版本，测试仅使用标准库。

```powershell
.\tests\relay.ps1
python -B -m unittest discover -s host/usage -p test_stats.py
python -B tests/smoke.py
python -B tests/test_release_docs.py
```

| 验证 | 覆盖范围 |
| --- | --- |
| `build.ps1` | 账号配置往返、首次使用、旧版残留、模型参数和内嵌文件哈希 |
| `tests/RelayChecks.cs` | 23 项命令故障分支、模拟 1920、选择、回读、并发编辑与异常回退 |
| `host/usage/test_stats.py` | 11 项日志关联、去重、北京时间、跨周期、隐私与队列重放 |
| `tests/smoke.py` | 解压成品测试真实中转进程、端口归属、连接文件、流式返回、模型目录、PNG 回读、IP、CSV 和退出清理 |
| `tests/test_release_docs.py` | 核对中英文指令、安装脚本摘要、面板版本、文档链接及桌面翻译 |

联调用临时目录、本机模拟供应商和现有图标作为测试返回，不执行真实授权、推理或生图。局域网桥接功能在回环地址上测试，设备来源由测试程序模拟。具体电脑的设备策略、网络、防火墙与账号权限需要单独验证。

## 源码地图

| 位置 | 作用 |
| --- | --- |
| `src/CodexLanSwitcher.cs` | 主窗口、配置读写、模型目录、桌面应用启停 |
| `src/Connection.cs` | 连接文件解析、预填、无界面校验 |
| `src/RelayHealth.cs`、`RelaySwitch.cs`、`MxcSwitch.cs` | 检测条件、确认、复测和撤回 |
| `src/tools/RelayImages.cs`、`src/image-recovery/` | 生图 MCP、会话排查与 PNG 校验 |
| `src/Language.cs` | 切换器、主机与生图工具的语言选择和中英文本 |
| `src/SharedControls.cs`、`host/HostWindow.cs` | 两端共用控件和主机控制台 |
| `host/host.py`、`host/winports.py` | 实例初始化、监听进程核验、启停、命名管道 |
| `host/gateway.py` | 受限的私网 HTTP 转发与 SSE |
| `host/usage/` | 用量采集、日志关联、周额度估算、SQLite 和中英文统计页 |
| `docs/` | 中英文静态网站、分角色配置指令和图文教程 |

## 发布检查

1. 在干净源码目录核对 Git 文件清单，排除实例数据、账号、会话、真实地址、连接文件和数据库。
2. 重新构建并运行测试，逐项核对两个 ZIP 的内容和 SHA-256。
3. 更新版本、安装脚本、网页及指令中的校验值。使用新版本标签，保留已发布的历史安装包。
4. 检查截图仅包含演示信息。从公开下载入口重新获取文件，逐项比对 `SHA256SUMS.txt`。

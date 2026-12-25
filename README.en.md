<p align="center"><img src="docs/media/mark.svg" width="74" height="74" alt=""></p>
<h1 align="center">Codex LAN</h1>
<p align="center"><a href="README.md"><strong>简体中文</strong></a>　·　English</p>
<p align="center"><strong>Windows switcher · Relay host · Usage dashboard</strong></p>
<p align="center">Switch between your personal account and a LAN relay. Join an existing relay or host one on your own PC.</p>
<p align="center">
  <a href="https://jackson-xxc.github.io/codex-lan-switcher/en/"><strong>Explore the app ↗</strong></a>　·　
  <a href="https://jackson-xxc.github.io/codex-lan-switcher/en/#setup">Set up with Codex</a>　·　
  <a href="https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2">Download v2.8.2</a>
</p>

## Which package do I need?

| Goal | Windows x64 download | Open after extraction |
| --- | --- | --- |
| Connect to a relay | **[Download client ZIP](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/CodexLanClient-v2.8.2-win-x64.zip)** | `CodexLanSwitcher.exe` |
| Host a relay, manage access and track usage | **[Download host ZIP](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/CodexLanHost-v2.8.2-win-x64.zip)** | `StartHost.exe` |

The client requires Codex desktop. The host includes the relay, admin panel, usage dashboard and Python runtime. You can run both on one PC in separate folders. Choose the ZIPs above for ready-to-run programs. GitHub’s **Source code** archives contain source files only.

[Installer](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/Install-CodexLan.ps1) · [SHA-256 checksums](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/SHA256SUMS.txt) · [Setup guide](docs/en/guides/start.md) · [Build and dependencies](docs/en/guides/development.md)

## Admin panel and languages

The host uses Router-For.ME’s open-source **[CLI Proxy API Management Center (CPAMC)](https://github.com/router-for-me/Cli-Proxy-API-Management-Center)**. This release bundles [v1.29.9](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/tag/v1.29.9). [Preview the dashboard](docs/media/cpamc-en.png) · [Preview OAuth Login](docs/media/management-en.png)

Codex LAN tracks stable CPAMC releases. After compatibility testing, updates ship in new host packages. Your installed panel stays on its current version until you upgrade. Wait for active requests to finish, click **Stop host**, then launch the new version from a fresh folder. [Upgrade instructions](docs/en/guides/start.md#upgrade-the-host-and-admin-panel)

Use the top-right language button in the switcher, host console or usage dashboard to choose **English / 简体中文**. Desktop apps follow Windows on first launch and remember your choice. CPAMC has a separate globe menu. The installer supports `-Language en` and `-Language zh`.

<table>
<tr><th width="50%">Switcher</th><th width="50%">Host console</th></tr>
<tr>
<td valign="top"><a href="docs/media/switcher-en.png"><img src="docs/media/switcher-en.png" alt="Connection import, switching and diagnostics" width="100%"></a></td>
<td valign="top"><a href="docs/media/host-en.png"><img src="docs/media/host-en.png" alt="Local services, usage and LAN access" width="100%"></a></td>
</tr>
</table>

## Set up with Codex

On the target PC, follow a link below and paste the full prompt into Codex. It asks Codex to check existing installations, verify the pinned script and ZIP, then prepare the selected app.

| Task | Copy a setup prompt | Plain text |
| --- | --- | --- |
| Join an existing relay | [Copy client prompt →](https://jackson-xxc.github.io/codex-lan-switcher/en/?role=client#setup) | [Read prompt](docs/en/commands/client.txt) |
| Set up a host and usage dashboard | [Copy host prompt →](https://jackson-xxc.github.io/codex-lan-switcher/en/?role=host#setup) | [Read prompt](docs/en/commands/host.txt) |

> [!IMPORTANT]
> A connection file contains a client key. Give Codex only the local file path or enter the details in the switcher. Keep the contents out of chat, Git and public uploads. You control account authorization, LAN access and the Codex restart. If the current session cannot run commands, use the manual setup below.

## First run

### Join an existing relay

1. Extract the client and open `CodexLanSwitcher.exe`. Click **Import file** and choose a JSON file from a trusted host. You can also enter the relay URL ending in `/v1` and the client key.
2. Check the address and save your work. Click **Use LAN relay**. The switcher tests local commands, asks for confirmation and verifies the model list before restarting Codex.
3. Start a new chat. To return to your own account, click **Use personal account**. The switcher leaves your login credentials intact.

### Run your own host

1. Open **StartHost.exe**. The first launch picks available ports, generates credentials and creates an empty usage database.
2. Click **Copy admin key** and open **Admin panel**. Sign in to the [CPAMC dashboard](docs/media/cpamc-en.png). Under [OAuth Login → Codex](docs/media/management-en.png), click **+** and authorize your account. You can also configure a compatible API in **AI Providers**. Return to the console and click **Refresh** to check available models.
3. For this PC, choose **Export local file**. To connect other devices, select a trusted adapter, click **Enable LAN**, then **Export LAN file**.
4. Click **Usage** to see activity by device and model. Closing the console leaves the service running. Use **Stop host** to shut it down.

> [!WARNING]
> LAN access uses unencrypted HTTP. Use it only on a controlled network and keep it off the public internet. The admin panel and usage dashboard listen on loopback. The host data folder contains accounts and keys. Share only the release packages.

## Usage dashboard

![Usage dashboard with sample devices, tokens and quota estimates](docs/media/usage-en.png)

*The screenshot uses simulated activity. A fresh deployment starts with an empty database.*

- **Devices and models** — Check tokens and coverage by source IP. View request counts, input and output by model.
- **Dates and exports** — Select today, 7 days, 30 days or a custom range and export CSV. Days follow UTC+8 in both languages.
- **Account quotas** — Quota checks are off by default. With enough data, the host estimates each IP’s weekly share. Never use estimates for billing.
- **Coverage** — The collector combines access logs and usage events for this relay only. It does not scan personal sessions. Missing token data counts toward the coverage gap.

## Windows checks and image recovery

| Windows error 1920 | Recover a PNG |
| --- | --- |
| ![Simulated repair prompt](docs/media/repair-en.png) | ![Local diagnostics and image recovery](docs/media/diagnostics-en.png) |
| Before switching, the client runs `Get-Location`. It offers **Repair and switch** only for startup error 1920 after PowerShell, MXC and temporary preference checks pass. If the retest fails, it checks the backup and attempts to undo the preference. | Relay mode registers `lan_images`. The helper saves verified PNGs in `CODEX_HOME\generated_images\LAN`. **Troubleshoot** can inspect images in a recent session. Check the dimensions before exporting a preview. |

## Guides

| Guide | Contents |
| --- | --- |
| [Setup and authorization](docs/en/guides/start.md) | First run, installer, commands, local and LAN access |
| [Architecture and data flow](docs/en/guides/architecture.md) | Gateway, keys, configuration snapshots, error 1920, MCP and usage calculations |
| [Troubleshooting and recovery](docs/en/guides/troubleshooting.md) | Port conflicts, HTTP errors, missing data, backups and removal |
| [Building and testing](docs/en/guides/development.md) | Code map, pinned dependencies, licenses and offline tests |

An independent community project unaffiliated with OpenAI. Use authorized devices and services under the applicable terms. No accounts or credits are included. The host depends on [CLIProxyAPI](https://github.com/router-for-me/CLIProxyAPI), [CPAMC](https://github.com/router-for-me/Cli-Proxy-API-Management-Center) and [Python](https://www.python.org/). See [third-party licenses](licenses/).

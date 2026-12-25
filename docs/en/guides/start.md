# Set up a relay or connect to an existing host

[Home](../../../README.en.md) · [简体中文](../../guides/start.md) · [Interactive guide](https://jackson-xxc.github.io/codex-lan-switcher/en/) · [Release](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2) · [Architecture](architecture.md) · [Troubleshooting](troubleshooting.md)

Use Windows 10 or 11 x64 with .NET Framework 4.8. The client needs a working installation of Codex desktop. Command checks primarily target the Microsoft Store build. The host includes its own runtime. A PC dedicated to hosting does not need Codex desktop.

| Goal | Download | Open |
| --- | --- | --- |
| Join a relay | [Client ZIP](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/CodexLanClient-v2.8.2-win-x64.zip) | `CodexLanSwitcher.exe` |
| Manage a relay and track usage | [Host ZIP](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/download/v2.8.2/CodexLanHost-v2.8.2-win-x64.zip) | `StartHost.exe` |
| Test both on one PC | Extract both ZIPs into separate folders | Start the host and export a local file first |

This independent community tool includes no provider accounts, access grants, credits or user data. Follow your provider’s terms and your device policies.

## Choose a language

- **Switcher and host console** — Click **简体中文** or **English** in the top-right corner. On first launch the apps choose Chinese for a Chinese Windows display language and English otherwise. They share your preference for future launches. Changing language preserves the current form, account and running services.
- **Usage dashboard** — Opening it from the console selects the console language. You can switch in the top-right corner. A direct visit uses your saved choice or the browser language.
- **CPAMC** — Use the globe menu at the top right of the admin panel. Its language setting is independent.
- **Installer** — The default is `-Language Auto`. Use `-Language en` or `-Language zh` for a single launch.

## Set up with Codex

Paste the [client prompt](../commands/client.txt) or [host prompt](../commands/host.txt) into Codex on the target PC. You can [copy the prompt online](https://jackson-xxc.github.io/codex-lan-switcher/en/#setup). It asks Codex to check for an existing installation, verify the pinned installer and ZIP, and run as the current user. Authorize accounts, enable LAN and switch Codex yourself. Give Codex only the local path to a trusted connection file.

If the current session cannot run commands, follow the manual instructions below.

## Connect a client

![Client switcher with a demonstration address](../../media/switcher-en.png)

1. Extract the full client archive and open `CodexLanSwitcher.exe`.
2. Enter the connection details and verify the host and port.
   - **Import file** fills in the form from `codex-local.json` on the same PC or `codex-lan.json` on another device. Both contain a secret. Store them privately and never upload their contents.
   - **Manual entry** takes a **Relay URL** ending in `/v1` and a **Client key**. Keep the host admin key on the host.
3. Wait for active work to finish and save it. Click **Use LAN relay**. If the command test finds Windows error 1920 and the comparison tests pass, choose **Repair and switch**, **Switch only** or cancel.
4. After you confirm, the client checks the model list before it restarts Codex. If Codex cannot exit normally, the switcher may terminate matching desktop processes. Avoid switching during an important task.
5. Start a new chat. Check the model selector and try `Get-Location`. Real chats and images can consume provider credits. Use `-Probe` below for a model-list check without inference.
6. To go back, save your work and click **Use personal account**. This restores the account configuration snapshot and retains your relay definition, saved client key and verified MXC preference. You still manage your own account login.

> On another device, `127.0.0.1` points to that device. Choose **Export LAN file** on the host for cross-device connections. Import a fresh file if the host address changes.

## Run the host

![Host console showing sample model counts and addresses](../../media/host-en.png)

1. Extract the full host ZIP and open **StartHost.exe**. The first launch generates random credentials and creates a private data folder and an empty usage database. Services start on loopback. If a default port is occupied, use the ports shown in the console.
2. Click **Copy admin key**, open **Admin panel** and verify that the address uses the host’s loopback relay port. Paste into **Management Key** and sign in to the [CPAMC dashboard](../../media/cpamc-en.png). Clear the clipboard afterwards. Avoid shared computers and clipboard sync.
3. Go to **OAuth Login → Codex**. Click **+** on the right of its card. The account holder completes authorization in the browser. Alternatively, configure a compatible API under **AI Providers** and confirm that it supports the required models and Responses protocol.
4. Return to the console and click **Refresh**. Check the model count before connecting devices. You can open the usage dashboard even with no accounts.
5. Click **Usage** to check collection. Account quota checks are off by default. Click **Enable quotas** and confirm if you need snapshots every five minutes. Availability depends on your provider.

### Two different dashboards

| Button | What it opens |
| --- | --- |
| [Admin panel](../../media/cpamc-en.png) | CPAMC shows request success, model counts and logs, and manages providers and authorizations. **Quiet for now** means there is no recent traffic. |
| [Usage](../../media/usage-en.png) | The host’s local dashboard shows tokens and coverage by source IP, model and date, with CSV exports. |

The admin panel uses Router-For.ME’s [CLI Proxy API Management Center (CPAMC)](https://github.com/router-for-me/Cli-Proxy-API-Management-Center) [v1.29.9](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/tag/v1.29.9). The dashboard’s `v8.0.17` identifies CLIProxyAPI. For the panel version, check **Local services** in the console or `panel_version` in `Host.cmd status`.

Both dashboards open from `StartHost.exe`. Clients do not need admin access. This screenshot shows the authorization page of an empty test instance.

![OAuth Login in CPAMC on a fresh test host](../../media/management-en.png)

### On the same PC

Choose **Export local file** and import `codex-local.json` into the switcher on this PC. The file contains the local client key. Keep it on the host.

### On other authorized devices

1. Under **Device access**, choose the trusted adapter’s private IPv4 address. Check your choice if you have a VPN or multiple adapters. Click **Enable LAN** and confirm.
2. The gateway uses this IP and the relay port. It forwards supported model and inference endpoints only. Admin and usage pages stay on the host. No firewall rules are created. Limit access to the selected relay port to trusted devices and keep the usage port private.
3. Click **Export LAN file** and save to a new local path. Transfer it securely to authorized devices. All devices using the same key share access. If a key leaks, choose **Reset LAN key** and distribute a fresh file. In-flight requests may continue.
4. Closing the console leaves the service running. **Stop host** shuts down this instance. After restarting Windows, start the host manually. Each fresh start keeps LAN access off until you enable it.

> The LAN gateway uses unencrypted HTTP. Keep it on a controlled network and off the public internet. On untrusted networks, use an encrypted tunnel or an existing HTTPS endpoint. See the [OWASP transport security guide](https://cheatsheetseries.owasp.org/cheatsheets/Transport_Layer_Security_Cheat_Sheet.html).

## Upgrade the host and admin panel

Codex LAN tracks stable CPAMC releases. Compatible updates ship with new host packages after testing. The installed panel stays unchanged until you upgrade.

1. Download and verify the host ZIP from the [v2.8.2 release](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2). Extract to a fresh folder. You can also use `.\Install-CodexLan.ps1 -Role Host -StageOnly` to prepare the files.
2. If an older service is active, a new console still connects to it. Wait for requests to finish and click **Stop host** in the old console. Closing the window leaves the service active.
3. [Make a private backup](troubleshooting.md#backups-upgrades-and-removal). As the same Windows user, start `StartHost.exe` in the new folder. The default instance keeps its ports, configuration, keys, authorizations and history. For a custom CLI instance, continue using the original `--home` path.
4. Refresh and verify host `2.8.2`, panel `1.29.9`, model count and collector status. Re-enable LAN on the trusted adapter if needed. Keep program files from different versions in separate folders.

## Optional installer

Get `Install-CodexLan.ps1` and `SHA256SUMS.txt` from the same [release](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2). In the download directory, review and verify the script. You can place the matching ZIP beside it for an offline install. Otherwise it downloads the archive from that release.

```powershell
$expected = 'c8cf2f7e64b1263ac40f274c89516de554e619a5c98fb29b6cf277ca70488ad6'
if ((Get-FileHash -LiteralPath .\Install-CodexLan.ps1).Hash -ne $expected) { throw 'Installer hash mismatch' }
Get-Content -LiteralPath .\Install-CodexLan.ps1
```

Choose one command for your task. If system policy restricts scripts, extract the verified ZIP manually.

```powershell
# Prepare and open the client
.\Install-CodexLan.ps1 -Role Client

# Prepare and open the host
.\Install-CodexLan.ps1 -Role Host

# Start locally without a window and report service status
.\Install-CodexLan.ps1 -Role Host -NoGui

# Use English for this launch
.\Install-CodexLan.ps1 -Role Client -Language en

# Prepare files only
.\Install-CodexLan.ps1 -Role Client -StageOnly

# Validate a file locally
.\Install-CodexLan.ps1 -Role Client -NoGui -ConnectionFile .\codex-lan.json

# Fetch the model list from a trusted host without inference
.\Install-CodexLan.ps1 -Role Client -NoGui -ConnectionFile .\codex-lan.json -Probe
```

By default, files go under `%LOCALAPPDATA%\Programs\CodexLanSwitcher\2.8.2\Client` or `Host`. The installer checks the archive and reuses an existing folder only when its files match. If files differ or extras are present, choose a new path with `-InstallRoot`. Store connection files outside the program folder.

## Host commands

Run these from the extracted host directory. They act on the current user’s instance. The host creates no startup task.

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

For a fresh instance, choose two free ports with `.\Host.cmd --relay-port 18317 --stats-port 18318 start`. Existing instances keep their ports. For a custom data directory, put `--home "path-to-folder"` before the command and use the same path each time. The graphical console manages the default instance only.

After confirming the adapter, run `.\Host.cmd lan <private-IPv4>` with an address assigned to this host. Use `.\Host.cmd export <new-file.json>` to export a LAN file. Running `.\Host.cmd rotate` invalidates previously distributed LAN keys.

[Next, troubleshoot connections, repair error 1920 or remove the app →](troubleshooting.md)

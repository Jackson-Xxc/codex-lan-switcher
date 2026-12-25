# Troubleshooting, backups and removal

[Home](../../../README.en.md) · [简体中文](../../guides/troubleshooting.md) · [Setup](start.md) · [Architecture](architecture.md)

## Find the cause

| Symptom | Check | What to do |
| --- | --- | --- |
| ZIP contains no executable | Download type | Get `CodexLanClient` or `CodexLanHost` from the [release](https://github.com/Jackson-Xxc/codex-lan-switcher/releases/tag/v2.8.2). |
| Host ZIP download stalls | PowerShell and network | Try Windows PowerShell 5.1, or place the ZIP from the same release next to the script. It verifies the local copy first. |
| Missing host component | Full extraction | Verify SHA-256 and keep `core`, `runtime` and `usage` beside the executable. Contact the administrator if device policy blocks execution. |
| Unexpected ports | Console or `Host.cmd status` | The first run selects free ports. An existing instance keeps its ports. Leave unrelated programs running. |
| Cannot open CPAMC | Host location | On the host PC, click **Admin panel** and enter the current admin key at the loopback address. LAN clients cannot open this page through the gateway. |
| Old panel still appears | `version` and `panel_version` in `Host.cmd status` | `check` only verifies package files. Wait for active requests to finish, stop the old host, start from the new folder and reopen **Admin panel**. [Upgrade instructions](start.md#upgrade-the-host-and-admin-panel) |
| Different languages across windows | Current app | Use the top-right switch in the client, console or usage page. CPAMC has a separate globe menu. An explicit `-Language` choice applies to that launch only. |
| Zero available models | Provider authorization | Authorize in the admin panel, then click **Refresh**. Check that the provider is enabled and supports the required protocol. |
| Another device times out | Private IPv4, adapter and network isolation | Confirm that LAN access is on, the file is a LAN export and routing allows the devices to connect. Restrict firewall access to trusted devices. |
| HTTP 401 | Key and connection type | Export a new file after resetting the key or changing hosts. Clients need only the client key. |
| HTTP 404 or 503 | Address, endpoint and service | Use a URL ending in `/v1`. If listing models works but inference fails, check the actual endpoint, provider connection and available quota. |
| Old chat still uses the previous connection | Session state | Save work, confirm the switch finished and test in a new chat. |
| Requests have no token data | Collection coverage | Check the latest collection time and errors. Avoid querying `usage-queue` yourself because it consumes the records. |
| No weekly estimates | Quota checks, authorization and available data | Enable quota checks if needed. Attribution requires one eligible account and a complete window. Allow time for snapshots after setup or a reset. |

## Windows commands fail

![Troubleshoot window with an empty session list](../../media/diagnostics-en.png)

1. Open **Troubleshoot**, locate the affected session by time and click **Inspect**. Check the specific error before changing settings.
2. Run **Test PowerShell**, then **Test MXC**. Retain your settings if policy prevents the test, the version lacks support, a timeout occurs or a retest fails. **Use LAN relay** also runs the automatic checks.
3. **Repair and switch** saves the settings and repeats the check. If the relay switched but repair could not be verified, check the relay and command status separately. Run `Get-Location` in a new chat.
4. To undo the MXC preference, click **Restore settings** if the configuration still matches the backup. Fully exit and reopen Codex. If you edited the configuration later, compare your backup first.

| Healthy sandbox | MXC unavailable |
| --- | --- |
| ![Normal switching](../../media/healthy-en.png) | ![Repair unavailable](../../media/no-mxc-en.png) |

## Recover generated images

Click **Open image folder**. If the full image is missing, open **Troubleshoot**, choose a session from the last seven days and click **Inspect**. Review dimensions and previews before clicking **Export PNG**. You can also select the Codex home folder containing `sessions`.

Some tool outputs contain only a thumbnail. A successful HTTP response cannot restore missing original pixels. After switching to the relay, reopen Codex and authorize image tools when prompted. Verify the previous attempt before retrying because each request may use credits.

## Read-only checks

In the host program folder, check the current instance. Its response gives the local dashboard port.

```powershell
$status = .\Host.cmd status | ConvertFrom-Json
$status | Select-Object running, version, panel_version, api, usage, models, relay, dashboard
if ($status.running) {
    Invoke-RestMethod "http://127.0.0.1:$($status.dashboard)/api/health"
}
```

The client accepts `--check-connection` to validate local JSON offline. After confirming the destination, use `--probe-connection` to fetch the model list with the client key. Both report a process exit code. See the [installer options](start.md#optional-installer).

| Code | Meaning |
| --- | --- |
| 0 | Check passed |
| 41 | Invalid file or URL |
| 42 | Connection failed or timed out |
| 43 | Invalid client key |
| 44 | Other HTTP error |
| 45 | No valid model list |

## Data locations

Default host data lives in `%LOCALAPPDATA%\CodexLanSwitcher\Host`. Client files are under `CODEX_HOME`, which defaults to `%USERPROFILE%\.codex`.

| Location | Contents |
| --- | --- |
| `%LOCALAPPDATA%\CodexLanSwitcher\language.txt` | Current user’s display language, `zh` or `en` |
| Host `private.json` | Plaintext secrets for administration, local, LAN and control access, plus ports and options. Keep it private. |
| Host `core\config.yaml` and `auth\` | Relay settings and provider authorizations. Never distribute them. |
| Host `data\usage.sqlite3` and `data\pending.json` | Usage, quota snapshots and pending batches with IPs and request metadata |
| Host `logs\access.log` | Minimal access log. Treat any error logs generated by the core as sensitive too. |
| Client `config.toml` and `cliproxyapi-models.json` | Connection settings and model catalog |
| Client `config.toml.account-mode-snapshot` and `mode-switch-backups\` | Account snapshot and prior settings, potentially including other services |
| Client `config.toml.before-mxc-*.bak` | Backup paired with a specific configuration |
| Client `lan-image-tools\` and `generated_images\LAN\` | Local image helper and PNG files |
| User variable `CLIPROXY_API_KEY` | Saved client key. Other processes running as this user may read it. It remains after switching back. |

## Backups, upgrades and removal

- **Back up the host.** Click **Stop host** and confirm `running=false` with `Host.cmd status`. Privately back up the entire data folder, including accounts, settings, the database and any WAL files. Restore to the same data path.
- **Upgrade.** Extract into a new program folder. Stop the old host before starting the new service. The default instance reuses existing data. Keep versions in separate folders.
- **Retire a client.** Save work and return to personal mode. Restore MXC settings separately if desired. Check whether other programs use `CLIPROXY_API_KEY` before removing it from Windows user environment variables. Keep any images and backups you need.
- **Retire a host.** Once devices have disconnected, revoke upstream access or rotate the LAN key as needed. Stop the instance. You can keep data separately from the program for recovery. Remove only firewall rules you created for this instance.

When reporting an issue, share the version, symptoms and a redacted summary. Exclude real IPs, connection files, credentials, sessions, authorization folders, databases and full logs.

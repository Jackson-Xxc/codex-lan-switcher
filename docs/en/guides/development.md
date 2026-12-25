# Build and test Codex LAN

[Home](../../../README.en.md) · [简体中文](../../guides/development.md) · [Architecture](architecture.md) · [Troubleshooting](troubleshooting.md)

## Build from source

Use Windows x64, Windows PowerShell 5.1 or PowerShell 7, and `csc.exe` from .NET Framework 4.8. Run these commands from the repository root.

```powershell
# Build both apps and image tools, then run configuration checks
.\build.ps1

# Rebuild and produce both ZIPs, the matching installer and SHA256SUMS.txt
.\package.ps1
```

The packaging script downloads the pinned components below, verifies them and caches them in `out\vendor`. Use `.\package.ps1 -Offline` with a complete cache. Only explicitly selected project files and verified dependencies enter the packages. Output goes to `dist`. Rebuilt archives usually have different checksums, so pair them with the installer from the same build. The installer in the repository root pins the published archives.

| Component | Pinned version | Purpose | License |
| --- | --- | --- | --- |
| CLIProxyAPI | [8.0.17, Windows amd64](https://github.com/router-for-me/CLIProxyAPI/releases/tag/v8.0.17) | Routing, accounts and management API | [MIT](../../../licenses/CLIProxyAPI.txt) |
| [CLI Proxy API Management Center (CPAMC)](https://github.com/router-for-me/Cli-Proxy-API-Management-Center) | [1.29.9](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/tag/v1.29.9) | Local admin panel | [MIT](../../../licenses/Management-Center.txt) |
| Python | [3.14.11, embedded Windows x64](https://www.python.org/downloads/release/python-31411/) | Host runtime | [Python and bundled licenses](../../../licenses/Python.txt) |

The host ships the licenses and unmodified upstream executable and panel. The client ZIP contains only the switcher and a bilingual quick start. Codex LAN is independent of the upstream teams and OpenAI.

## Tracking CPAMC updates

Codex LAN tracks stable CPAMC releases. Updates ship with new host packages after compatibility checks. Installed hosts keep their current panel until the operator upgrades. Before publishing, compare the bundled version with the [latest stable release](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/latest).

```powershell
.\package.ps1 -CheckPanelUpdate
```

This command compares release metadata and the SHA-256 for `management.html`. It leaves installed components unchanged. The current pin is `v1.29.9` with SHA-256 `63930daf9177d0796772922d5192db6db75cada7b6415b529a4a21c0fb5e675a`.

1. Check upstream release notes, asset digest and license before changing `PANEL_VERSION` and `PANEL_SHA` in `host/host.py`. Investigate any change to the digest of an existing version.
2. Packaging caches `out\vendor\management-v<version>.html`. Packaging and startup check the same digest for the original asset.
3. Check the sign-in screen, dashboard, OAuth Login, routing and usage in both languages on an empty instance. Test that upgrades preserve the authorization directory, ports and history. Publish a new host ZIP and matching checksums once the checks pass.

## Run tests

After packaging, run the following with Python 3.11 or later on the development machine. The Python tests use the standard library.

```powershell
.\tests\relay.ps1
python -B -m unittest discover -s host/usage -p test_stats.py
python -B tests/smoke.py
python -B tests/test_release_docs.py
```

| Check | Coverage |
| --- | --- |
| `build.ps1` | Account configuration round trips, first run, old settings, model parameters and embedded hashes |
| `tests/RelayChecks.cs` | 23 cases including simulated error 1920, user choices, retests, concurrent edits and rollback |
| `host/usage/test_stats.py` | 11 cases covering log matching, deduplication, UTC+8 dates, quota periods, privacy and queue replay |
| `tests/smoke.py` | Extracted apps, actual relay process, port ownership, connection files, streaming, model lists, PNG verification, source IPs, CSV and shutdown |
| `tests/test_release_docs.py` | Both setup prompts per language, installer digest, panel pins, document links and desktop translations |

Integration checks use temporary data, a local provider stub and an existing icon for image responses. They require no external authorization, model call or image generation. The gateway runs over loopback with simulated sources. Verify network policies, firewall rules and provider permissions in your own environment.

## Code map

| Location | Purpose |
| --- | --- |
| `src/CodexLanSwitcher.cs` | Main window, settings, model list and Codex lifecycle |
| `src/Connection.cs` | Connection files, form import and headless checks |
| `src/RelayHealth.cs`, `RelaySwitch.cs`, `MxcSwitch.cs` | Command checks, confirmation, retest and rollback |
| `src/tools/RelayImages.cs`, `src/image-recovery/` | Image MCP, local session inspection and PNG checks |
| `src/Language.cs` | Shared language choice and strings for desktop and image tools |
| `src/SharedControls.cs`, `host/HostWindow.cs` | Shared controls and host console |
| `host/host.py`, `host/winports.py` | Instance setup, listener verification, lifecycle and named pipes |
| `host/gateway.py` | Private IPv4 forwarding and streaming |
| `host/usage/` | Collection, log matching, weekly estimates, SQLite and bilingual dashboard |
| `docs/` | Static site, prompts and guides in English and Simplified Chinese |

## Release checks

1. Review the Git file list in a clean source directory. Exclude live instance data, accounts, sessions, real addresses, connection files and databases.
2. Rebuild, run the checks, inspect the contents of both ZIPs and verify SHA-256.
3. Update the version, installer and checksums in both languages, including the prompts embedded in the site. Use a fresh tag and preserve old release assets.
4. Verify that screenshots use demo data. Download the public artifacts and check them against `SHA256SUMS.txt`.

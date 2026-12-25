# Connections, switching and usage

[Home](../../../README.en.md) · [简体中文](../../guides/architecture.md) · [Setup](start.md) · [Troubleshooting](troubleshooting.md) · [Build and tests](development.md)

## How a request reaches the provider

```mermaid
flowchart LR
  switcher["Switcher"] -->|User settings| codex["Codex desktop"]
  codex -->|Same PC| core
  codex -->|LAN| gate["Private IPv4 gateway"]
  gate -->|Allowed endpoints| core["CLIProxyAPI on loopback"]
  core -->|Authorized credentials| upstream["Model provider"]
  manager["Local CPAMC panel"] -->|Admin key| core
  core -->|Usage queue and access records| collector["Local collector"]
  collector --> db[("SQLite")]
  db --> stats["Local dashboard and CSV"]
```

The client handles configuration and diagnostics. The host runs [CLIProxyAPI v8.0.17](https://github.com/router-for-me/CLIProxyAPI/releases/tag/v8.0.17) with [CLI Proxy API Management Center (CPAMC)](https://github.com/router-for-me/Cli-Proxy-API-Management-Center) [v1.29.9](https://github.com/router-for-me/Cli-Proxy-API-Management-Center/releases/tag/v1.29.9). You choose a provider you can use. The switcher includes no model service or credits.

### Host processes and ports

- `StartHost.exe` runs the bundled Python runtime. `host.py` verifies the core executable and panel, then initializes private settings, an authorization directory and a usage database on first run. The current user’s local directory holds instance data.
- The preferred relay and usage ports are `8317` and `8318`. On first launch each can advance in steps of 10000 through five candidates. Existing instances keep their ports and refuse to start if a conflict appears. You can specify ports for a new instance.
- `winports.py` reads the Windows IPv4 and IPv6 [TCP listener and process tables](https://learn.microsoft.com/en-us/windows/win32/api/iphlpapi/nf-iphlpapi-getextendedtcptable). It verifies the loopback listener PID before sending admin credentials or forwarding requests. Binding one IPv4 socket alone cannot establish that the port is free.
- Each instance directory has a lock and an authenticated local named pipe. A Windows Job Object supervises the host and its children. Closing the console leaves the service running. **Stop host** ends this instance. The program creates no Windows service, scheduled task or startup entry.
- By default, the panel uses `http://127.0.0.1:<relay-port>/management.html`. The usage dashboard uses `http://127.0.0.1:<usage-port>/`. The management API needs the admin key. The dashboard checks the Host header and limits cross-site reads on loopback, but has no separate login. Other users or programs with access to the local port may see the statistics. Use a trusted PC.
- The core runs with `-local-model` and the bundled panel’s automatic updates disabled. Keep the generated binding, ports, admin and local keys, authorization directory and usage queue configuration intact. Changing them from the panel can put the service out of sync with the console.

### Panel versions and languages

Packaging and startup use the same `PANEL_VERSION` and `PANEL_SHA` in `host/host.py`. The host bundles the unmodified upstream `management.html`. The console opens it on loopback with the panel version in the URL to distinguish browser caches. `Host.cmd check` reports the files on disk. `Host.cmd status` reports the active instance. Opening a new console leaves an existing service in place.

Codex LAN tracks stable CPAMC releases and ships tested changes in new host packages. The running host never silently replaces the panel. [See the release checks](development.md#tracking-cpamc-updates).

The switcher and host share a per-user display language. The usage page looks for `lang=en` or `lang=zh` in its URL, then a saved browser preference, then the browser language. CPAMC manages its own locale. Language changes preserve the reporting time zone, request format and account configuration.

### Connection files and the LAN gateway

The only accepted fields are `format`, `base_url` and `client_key`. The format is `codex-lan-v1`. A file carries a client credential and contains no commands, account tokens, admin password or provider key. Keep it private.

| File | Intended use | Authentication |
| --- | --- | --- |
| `codex-local.json` | Same PC | Core checks the local client key |
| `codex-lan.json` | Authorized devices on a trusted network | Private gateway checks a separate LAN key |

LAN access starts off. When enabled, the gateway binds to the private IPv4 address you select and uses the same port number as the loopback core. It accepts only private IPv4 sources. After validating the LAN key, the gateway substitutes the local client key and reconstructs source information from the connection. The core trusts forwarded information only from its loopback proxy. Rotating the LAN key affects every client that uses it. In-flight requests may continue.

The gateway allows `GET /v1/models` and POST requests to `/v1/responses`, `/v1/responses/compact`, `/v1/chat/completions`, `/v1/completions`, `/v1/messages`, `/v1/images/generations` and `/v1/images/edits`. It supports chunked requests and SSE streaming with up to 16 concurrent connections and a 64 MiB request body limit. It excludes WebSockets, the management API, the usage dashboard and arbitrary URL forwarding.

> The gateway uses HTTP without TLS. Keys authenticate requests but cannot encrypt traffic. Shared keys cannot identify individuals, and source IPs are only a diagnostic aid. Chat content, tool results, code and reference images may travel through the host to the provider. Send only data that the host and provider are authorized to process.

## What the switcher changes

The client reads `CODEX_HOME`, defaulting to `%USERPROFILE%\.codex`.

| Stage | Behavior |
| --- | --- |
| Connection | Import reads local JSON only. Editing the URL clears the input key. The client reuses a saved key only when the URL matches the configured relay. Manual HTTP or HTTPS URLs must end in `/v1`. |
| Command check | A fixed `Get-Location` probe runs in an isolated temporary directory without model requests or chat history. |
| Confirmation | Review the interruption warning and cancel if needed. After confirmation the client requests `/v1/models?client_version=0.177.1` with redirects disabled. The key stays out of the URL. |
| Model check | The list must be valid and nonempty. For Codex-style `models`, the switcher verifies identifiers and checks the candidate catalog through the desktop CLI when available. A compatible API supplying only nonempty `data` uses the default client catalog. Model flags follow the server. |
| Switching | After validation, the tool closes Codex, backs up settings and writes the relay definition, catalog and image integration. It checks for concurrent changes before replacing files and reads them back afterwards. |
| Saved key | The current user’s `CLIPROXY_API_KEY` holds the key. The configuration references the variable name. Switching back keeps the connection available for later use. |
| Restore | Personal mode uses the saved snapshot and removes the relay catalog reference and image tool registration. It retains the relay definition and verifiable MXC preference. You may need to merge manual changes made during relay mode from a backup. |

The main settings are `model_provider = "cliproxyapi"` and `[model_providers.cliproxyapi]`. This uses the `responses` protocol with WebSockets off and zero streaming retries. The switcher leaves `auth.json` and personal model availability alone. Test in a new chat. The desktop process, an existing session and provider authorization have separate states.

### When Windows error 1920 is repairable

```mermaid
flowchart TD
  a["Run Get-Location in the current sandbox"] --> b{"Result"}
  b -->|Pass| c["Confirm switch"]
  b -->|Process startup error 1920| d["System PowerShell comparison"]
  b -->|Timeout, policy or other failure| e["Explain the failure and keep sandbox settings"]
  d -->|Pass| f["Force MXC for a test"]
  f -->|Pass| g["Retest with temporary prefer_mxc"]
  d -->|Fail| e
  f -->|Fail| e
  g -->|Fail| e
  g -->|Pass| h{"User choice"}
  h -->|Repair and switch| i["Verify relay, back up and set preference"]
  h -->|Switch only| c
  h -->|Cancel| j["Leave configuration unchanged"]
  i --> k["Retest the current sandbox"]
  k -->|Pass| m["Keep repair"]
  k -->|Fail| n["Undo MXC preference if the backup still matches"]
```

Repair requires the exact startup error, a local user home, an editable configuration and successful comparison tests. The tool sets `prefer_mxc = true` under `[features]` without enabling full access. MXC can isolate files and networking differently from the previous sandbox. Support depends on the client and device policy. If the retest fails, the switcher compares the current settings with the backup before attempting to undo only this preference. New edits take priority and may require manual review.

![Repair choices for a simulated Windows error 1920](../../media/repair-en.png)

## Saving and recovering images

In relay mode the client extracts and verifies its embedded `LanImages.exe` and registers `[mcp_servers.lan_images]`. MCP uses standard input and output without opening a network listener. A third-party integration with the same name blocks replacement.

- The `generate_or_edit_image` tool uses `/images/generations` for generation and `/images/edits` for reference-based edits. The helper requests `gpt-image-2`, which requires a provider supporting that model and endpoint.
- For edits, the file picker accepts one to four PNG or JPEG images totaling at most 24 MB. Selected images go to the configured relay. Canceling the picker sends no request.
- The helper checks the PNG signature, dimensions, chunk checksums and end marker. After writing to `generated_images\LAN`, it reads back the file and returns a preview and the original path. HTTP 200 alone cannot verify a saved image. Tool permissions and client support also matter.
- **Troubleshoot** can inspect saved images and candidate images in a selected local session from the last seven days. A tool preview may be a thumbnail. Missing original data cannot be reconstructed from the log. Inspection does not run generation again.

## How usage is counted

![Simulated activity from four sample IP addresses](../../media/usage-en.png)

1. Every five seconds the collector reads this instance’s `/v0/management/usage-queue`. It keeps usage fields only, stages a pending batch and writes a SQLite transaction. Restarting replays unfinished batches. Identifiers prevent duplicate events.
2. The collector joins source IPs, statuses and request IDs from access logs to usage events. For short IDs, it matches the final eight UUID characters, the endpoint and completion time within 15 minutes in either direction. A match must be unique on both sides. Ambiguous usage stays unattributed. One request can have multiple events from provider retries.
3. Filters, charts and CSV exports use completion times in UTC+8. Cached tokens are part of input and reasoning tokens are part of output. The upstream total takes precedence, falling back to input plus output. Coverage counts requests with token data. Usage events take precedence when determining failure because a streamed request can fail after HTTP 200.
4. Optional quota checks take a provider snapshot every five minutes through the local management API. Unsupported providers or missing authorization can leave gaps. Estimates require one attributable Codex account and a complete weekly window. The collector splits quota increases across IPs by token share within continuous intervals, respecting reset times. Gaps over 11 minutes, unknown sources and unmatched usage appear separately. **These figures are estimates. Never use them for billing.**
5. Reading the queue consumes records. Retention is set to 3600 seconds. Additional readers split the stream. Core restarts, prolonged collection outages or a failure between retrieval and staging can lose token data. Access logs recover only some counts and sources. The collector monitors this instance alone and does not inspect personal Codex sessions.

[Next, locate your data, back up settings and troubleshoot →](troubleshooting.md)

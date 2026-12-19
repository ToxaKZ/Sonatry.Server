# Connect Sonatry to Codex or Claude

Follow the [build and model setup](README.md#build-and-run), enable MCP, then start `Sonatry.Server`. The MCP plugin uses the same application services, sessions, archive and settings as TUI, CLI, HTTP and Web. Run the commands below from the repository root (`Sonatry.Server/`). The examples use `http://127.0.0.1:18760`, with MCP at `/mcp`.

```sh
export SONATRY_CORE_LIBRARY="$PWD/../Sonatry.Core/target/release/libsonatry_core.dylib"
export SONATRY_DATA_LIBRARY="$PWD/../Sonatry.Data/target/release/libsonatry_data.dylib"
dotnet build Sonatry.slnx -c Release
dotnet apps/Sonatry/bin/Release/net10.0/Sonatry.dll interfaces enable mcp \
  --config /absolute/workspace/.local/server/sonatry.json
dotnet apps/Sonatry.Server/bin/Release/net10.0/Sonatry.Server.dll \
  --config /absolute/workspace/.local/server/sonatry.json --urls http://127.0.0.1:18760
```

Use `interfaces use mcp` with the same configuration path to select MCP as the sole interface. TUI, CLI, MCP and Web are selected at server startup. The bootstrap `interfaces` command writes the configuration file. To toggle public HTTP immediately on a running host, use connected TUI/Web settings or `cli config interface enable|disable http --server URL --config PATH`. TUI and CLI keep using their separate client transport.

At first startup, the server creates `sonatry-host-read` and `sonatry-host-owner` in the credential store beside that configuration. Client configuration contains the credential name. Provider API keys are entered through Sonatry CLI/TUI/Web credentials settings.

## Stdio connection

`Sonatry.Mcp` forwards MCP requests to the running HTTP host. It uses the official .NET MCP SDK for both transports and has no Core dependency. Closing the client leaves server sessions and analysis jobs running.

Use absolute paths in the commands below. `--config` must point to the same configuration used by the host, so the bridge can resolve its host credential.

```sh
codex mcp add sonatry -- dotnet \
  /absolute/workspace/Sonatry.Server/apps/Sonatry.Mcp/bin/Release/net10.0/Sonatry.Mcp.dll \
  --server http://127.0.0.1:18760 \
  --config /absolute/workspace/.local/server/sonatry.json \
  --token-credential sonatry-host-read

claude mcp add --transport stdio sonatry -- dotnet \
  /absolute/workspace/Sonatry.Server/apps/Sonatry.Mcp/bin/Release/net10.0/Sonatry.Mcp.dll \
  --server http://127.0.0.1:18760 \
  --config /absolute/workspace/.local/server/sonatry.json \
  --token-credential sonatry-host-read
```

For a client that accepts JSON or TOML, generate local connection files:

```sh
python3 scripts/mcp-config.py --config /absolute/workspace/.local/server/sonatry.json \
  --server http://127.0.0.1:18760
```

This writes `claude.json` and `codex.toml` under `/absolute/workspace/.local/server/mcp-clients/`. It does not change either client's settings. The files contain absolute launch paths and credential references, with no token values. The stdio bridge defaults to `sonatry-host-read` when `--config` is provided. `--token-env NAME` is also supported.

## Tools and permissions

The shared operation catalog exposes dynamic tools named `sonatry_operation_<id>`. Calls accept `{ "input": { ... }, "confirmed": false }`. The input schema matches HTTP, CLI, TUI and Web; the operation version and result schema are in the tool's `_meta.sonatry` metadata (`outputSchema`). Permissions, `--mcp-control` and enabled processing plugins determine which tools are available. Discovery and calls read the current catalog, so a disabled module rejects an old tool call.

Editing operations require the revision read by the client. `notes.get` returns
`{ "text": "...", "revision": 0 }`; notes, draft and goal writes take
`expectedRevision`, and full `config.update` takes the configuration revision.
On `revision_conflict`, read the current state before retrying. Confirm destructive
operations through the documented `confirmed` field; typed HTTP routes also
require explicit confirmation. These rules apply at the shared command boundary.

`panels.read-many` accepts visible source references and the selected source.
Plugin-defined tabs, inspector sections, annotations and panel actions use this
same context in TUI and Web. Source-aware artifact queries return results for the
requested segment revisions, rather than requiring clients to scan all history.

`archive.export` returns a download ID for JSON/Markdown/SRT/VTT; `audio.list` and `audio.download` cover retained tracks. Download URLs require bearer authentication and contain no token. `imports.upload` describes trusted WAV upload through `/transfers/v1/imports`, and `imports.list` lists managed import IDs for `sessions.start`. The client or user transfers the binary file directly. Enter credential values in CLI/TUI/Web; a sensitive MCP tool returns setup instructions without requesting the secret from the model.

When enabled, MCP exposes read operations by default, including archive search, transcripts, saved analyses, job status and capture source discovery. Plugins can also expose read-only session tools. Discovery lists devices and their permission status. Transcript and search tools return bounded pages, and each response is limited to 64 KiB.

To expose processing tools, start the host with `--mcp-control` and explicitly select a credential with `control` permission. The owner credential has `read`, `control` and `configure`; the read credential has only `read`. Both checks apply: enabling the tools does not grant the read credential control.

Control tools can create sessions from previously uploaded managed WAV imports, cancel or gracefully stop a session, request audio permissions, start device capture, or start analysis. Capture starts only through an explicit start call. Analysis returns a job ID and may use the configured remote provider, so enable remote transfer only when you intend to send meeting text to it. Device/permission availability is reported by the source module. Graceful stop drains captured speech; cancellation aborts processing.

The standard application composition registers Sonatry Notes services for editing notes, goals and follow-up drafts and reviewing task proposals. The same control profile supports those operations, cancelling jobs and invoking panel actions. Read a proposal or panel first so you can use its current revision or action. Archive deletion requires confirmation of the selected meeting.

Server and embedded TUI jobs use the same `BackgroundJobService`. Job history stays in `server-jobs.json` beside the configuration, with the existing JSON fields and statuses. The service permits up to four active jobs and retains 128 history entries. A restart marks unfinished work as interrupted and does not retry provider calls automatically.

`sonatry_preview_recording` repeats a managed audio import's selected excerpt using a draft configuration. It requires both `control` and `configure`. `sonatry_save_preview` saves an unchanged successful result with `configure` permission and checks the base configuration revision. Preview results do not create archived meetings. Apply saved processing settings through the normal reload operation when the host is idle.

With `configure` permission, `sonatry_config` reads settings, `sonatry_config_mutate` saves changes and `sonatry_config_reload` applies processing settings. Public HTTP changes apply immediately. Other interface changes take effect at server startup. Enter credential values through CLI, TUI or Web.

For a Claude connection that can manage recordings, start the host with `--mcp-control` and generate a separate connection using the owner credential:

```sh
python3 scripts/mcp-config.py --config /absolute/workspace/.local/server/sonatry.json \
  --server http://127.0.0.1:18760 --token-credential sonatry-host-owner \
  --output /absolute/workspace/.local/server/mcp-clients/control
claude --mcp-config /absolute/workspace/.local/server/mcp-clients/control/claude.json --strict-mcp-config
```

Ask Claude to list sources and suggest devices first. For an online call, it can select microphone and system audio as separate tracks, request microphone permission, then call `sonatry_start_capture` with the selected IDs and a stable request key. `sonatry_sessions` and `sonatry_transcript` show progress; `sonatry_stop_session` finishes recording and processes the tail. The server continues running if Claude disconnects. Starting a recording requires your request; listing sources starts no recording.

Acceptance through an actual Claude client remains pending. The .NET SDK verifier below checks the transports and server; it does not verify Claude login or hardware audio permissions.

File sessions accept managed import IDs. MCP never accepts an arbitrary server filesystem path. Import the WAV through CLI/TUI/Web or the protected transfer endpoint first. HTTP scopes use the same checks as MCP; plugin and credential settings require `configure` permission. There is no endpoint for reading credential values.

## Verification

The integration verifier starts an isolated host and connects the official MCP SDK over HTTP and stdio. From the repository root, use the public [WAV and model](https://github.com/ToxaKZ/Sonatry#transcribe-a-wav) under `../.local/audio` and `../.local/models`. Create a longer copy with FFmpeg for cancellation tests. Reports go in `../.local/server-verification/`. The verifier runs local Whisper without device capture or remote inference.

```sh
ffmpeg -n -stream_loop 9 -i ../.local/audio/jfk.wav -c:a pcm_s16le ../.local/audio/long.wav
dotnet run --project tests/Sonatry.Server.Verification -c Release -- ..
```

Enable the HTTP interface to use the authenticated OpenAPI document at `/api/v1/openapi.json`. SSE session events support bounded replay using `after` or `Last-Event-ID`. If replay is unavailable, fetch the session snapshot and reconnect from its `lastEventSequence`.

Plugin API 3 exposes named session queries as aliases of the shared operation catalog. Existing MCP tool names remain available; aliases use the same handler and response limits as operation calls. External plugins must be rebuilt for API 3.

For an isolated verification port or a published candidate, set `SONATRY_VERIFY_URL` and `SONATRY_SERVER_DLL` before running the verifier. The default executable comes from the verifier's build output, including builds made with `--artifacts-path`.

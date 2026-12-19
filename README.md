# Sonatry.Server

[Sonatry](https://github.com/ToxaKZ/Sonatry#readme) / [Build and run](#build-and-run) · [Connect MCP](MCP.md) · [MIT](LICENSE)

Sonatry's standalone server and .NET 10 clients. Version
`0.2.0-alpha.1` uses the independent Rust Core and Data libraries through
`Sonatry.Net` and `Sonatry.Data.Net`. The tested native target is macOS ARM64.
The previous managed audio engine remains in the separate legacy repository.

## Build and run

Use .NET SDK 10.0.403. Clone [Net](https://github.com/ToxaKZ/Sonatry.Net) and [Plugins](https://github.com/ToxaKZ/Sonatry.Plugins) beside this repository. Build [Core and Data](https://github.com/ToxaKZ/Sonatry#open-the-desktop-app) in the same parent directory and download the [Whisper base model and public sample](https://github.com/ToxaKZ/Sonatry#transcribe-a-wav).

Run these commands from `Sonatry.Server`. Give the server its own state directory, separate from NoteTaker and the legacy host.

```sh
export SONATRY_CORE_LIBRARY="$PWD/../Sonatry.Core/target/release/libsonatry_core.dylib"
export SONATRY_DATA_LIBRARY="$PWD/../Sonatry.Data/target/release/libsonatry_data.dylib"
dotnet restore Sonatry.slnx --locked-mode
dotnet build Sonatry.slnx -c Release --no-restore
mkdir -p ../.local/server
dotnet run --project apps/Sonatry -c Release --no-build -- \
  cli config init --config ../.local/server/sonatry.json
dotnet run --project apps/Sonatry -c Release --no-build -- \
  cli plugins set whisper modelPath "$PWD/../.local/models/ggml-base.bin" --config ../.local/server/sonatry.json
dotnet run --project apps/Sonatry.Server -c Release --no-build -- \
  --config ../.local/server/sonatry.json --urls http://127.0.0.1:18760
```

Leave that terminal running. In a second terminal, from the same repository, list the host operations and open the terminal UI.

```sh
dotnet run --project apps/Sonatry -c Release --no-build -- \
  cli operations list --config ../.local/server/sonatry.json --server http://127.0.0.1:18760
dotnet run --project apps/Sonatry -c Release --no-build -- \
  tui --config ../.local/server/sonatry.json --server http://127.0.0.1:18760
```

The clients read the host credential from the configuration directory. Keep that whole directory private. The default archive is `meetings-vnext.db`. To migrate an earlier archive, use [LegacyImport](tools/Sonatry.LegacyImport/README.md) on a copy.

## Run the tests

From the first terminal after stopping the server, keep the two library variables set and use the public fixtures from above.

```sh
export SONATRY_TEST_MODEL="$PWD/../.local/models/ggml-base.bin"
export SONATRY_TEST_WAV="$PWD/../.local/audio/jfk.wav"
dotnet test Sonatry.slnx -c Release --no-build
```

## Runtime boundaries

| Component | Owns |
| --- | --- |
| Rust Core, wrapped by `Sonatry.Net` | Sessions, graph validation/execution, bounded queues, sources, preprocessing, segmentation and ASR modules. |
| Rust Data, wrapped by `Sonatry.Data.Net` | SQLite schema, exact segment revisions, atomic artifacts/documents, FTS5 and PCM chunks. |
| `Sonatry.Core` in the sibling `Sonatry.Net` repository | The .NET `CoreHost`/`CallSession` facade, event subscriptions and native audio observers. It delegates processing to Rust. |
| `Sonatry.Application` in `Sonatry.Net` | Shared session/archive services, independent segment postprocessing and operations. |
| `Sonatry.Net.Host` in `Sonatry.Net` | Plugin composition, runtime lifetime, credentials, replay, background jobs and common control operations. |
| Optional host bridges in `Sonatry.Net` | Registration, settings and host integration for native ASR, VAD, sources, meters and Data storage. Audio and database processing run in Rust. |
| `Sonatry.Plugins` | Shared .NET providers, analysis, translation, rules, Notes, automation and the standard `Sonatry.Composition` package. |
| `Sonatry.Notes` in `Sonatry.Plugins` | Meeting analysis, notes, drafts and task proposal review with exact source links. |
| `Sonatry.Server.Runtime` | Server transports, file transfers and adapters over the common Host controls. |
| TUI, CLI, MCP, HTTP and Web plugins | Their transports and views over the shared application services. |

`HostRuntime.Create(configuration, path, catalog)` from the sibling
`Sonatry.Net` repository embeds the runtime in the current process. It opens no HTTP listener. The application chooses its plugin
catalog and can add Notes with `AddSonatryNotes`. `RuntimeComposition` from
`Sonatry.Plugins/src/Sonatry.Composition` provides the same standard catalog
for Server and embedded NoteTaker. The SDK example
is in `samples/Sonatry.SdkExample`; the smaller independent native SDK example
is in the sibling `Sonatry.Net` repository.

The Avalonia `Sonatry.NoteTaker` application embeds this composition and
`HostControlService` directly. Its windows, the local TUI and the standalone
server use the same 47 Host control operations. NoteTaker references the shared
composition directly and has no project dependency on this repository.
The server adds six operations
for its transports. The thin Core/Data SDK packages do not depend on Host,
Notes, Avalonia or the server executable.

The standalone server owns its runtime and archive. Closing a connected client
does not stop its session. Each session has its own cancellation and graph;
`Stop` drains the source and processes its tail, while `Cancel` interrupts it.
A failed audio observer cancels its native producer before completing the failed
managed session.

## Plugins and settings

A .NET host package implements `IHostPlugin`. It can provide application
services, operations, panels, segment processors or native processing
registrations. `NativeModuleRegistration` explicitly declares each native
instance; one .NET package can register several instances. A processing module
runs through its Rust factory or compatible native extension ABI.

The native bridges are separate optional projects in `Sonatry.Net/src`.
Reusable .NET plugins and Composition live in `Sonatry.Plugins/src`; their
assembly names, package IDs and plugin type IDs remain unchanged. This
repository contains server transports, client interfaces and integration tests.

.NET plugin manifests use **API 3**. API 1/2 bundles are rejected before
registration. This version removes the managed processing extension API:
`ISpeechRecognizer`, `ISpeechSegmenter`, `IPipelineModule` and their managed
runners have been replaced by native processing contracts. Rebuild application
plugins against the new contracts. Native processing ABI versioning is separate
from the .NET host plugin API.

For a .NET package, copy its complete bundle into a subdirectory of `plugins/`
beside the configuration. It contains `plugin.json`, the entry DLL, matching
`.deps.json` and private dependencies. Then use Settings to add/configure/enable
an instance and apply the configuration while the host is idle. Replacing a
loaded bundle requires restarting the process. The external statistics example
adds shared operations and TUI/common panels without modifying the shell.

For an external native audio processor, add its **absolute library path** to
`nativeModuleLibraries` in the full configuration. This can be an explicit file
edit or the revision-checked common `config.update` operation. Save this first;
subsequent catalog reads discover the new factory, its ports and parameter
schema. Add an instance through normal plugin settings, then apply/reload it.
There is no separate native installer. The first C extension ABI supports
`audio.frame` preprocessing; other native roles use Rust `ModuleFactory`.

```json
{
  "nativeModuleLibraries": ["/plugins/libsonatry_gain.dylib"],
  "plugins": {
    "gain": {"type":"example.gain","enabled":true,"settings":{"gain":"1.5"}}
  }
}
```

The snippet shows fields to add to the complete configuration. Native module
metadata supplies the generic form. Runtime-only and presentation-only plugins
can omit UI contributions. `ISessionRequestTransform` lets a host plugin expand
its own configuration into a graph before native session creation. The meter
plugin uses this to expand a source wrapper into a normal processing node;
Core and `CallSession` contain no meter-specific processing order.

Whisper, Parakeet, fixed segmentation, energy VAD, Silero and CoreAudio are
separate native modules. Parakeet/Silero use sherpa-onnx **2.0.3**. Their .NET
configuration packages retain RID runtime assets and locate the bundled C
library; an explicit `libraryPath` setting or `SONATRY_SHERPA_LIBRARY` overrides
it. Model files are selected separately in module settings.

Whole-meeting analysis, segment postprocessing and LLM access remain distinct
plugins. They can select different configured provider instances. Enter keys
through trusted CLI/TUI/Web input. Configuration stores credential references;
MCP never accepts or returns secret values. Remote providers remain disabled
until explicitly enabled.

## Graphs, audio and replay

A graph declares nodes, typed port connections and named outputs. The profile
provides the default graph; each track can override it. Source, segmenter and
recognizer IDs refer to configured native instances. `$source` selects the
track's source; the .NET facade resolves legacy profile aliases before passing
the graph to Core.

`transcript` outputs build the primary structured transcript. Other outputs
publish `pipeline.output` events. Explicitly selected audio outputs are read as
binary float buffers through the SDK. Live capture's `archive.audio` output is
persisted as PCM16 by the selected native Data archive, including clock gaps;
the final queue is drained before session completion. Meter readings come from
the real native signal and are displayed as RMS/peak and amplitude histograms.

The retained archive exports WAV for playback/download. Ordinary WAV retention
imports the original PCM16 file, including its channel count. Live canonical
frames are mono 16 kHz. Original text remains separate from derived artifacts;
postprocessing references exact segment IDs/revisions and does not delay ASR.

Recognition replay uses the same native engine with an isolated configuration
snapshot and a selected WAV excerpt. TUI, CLI and server adapters share
`RecognitionPreviewService`. A tested configuration is saved explicitly with
revision checks. Changing the graph of an active recording is not implemented.

With Sonatry.Core checked out next to this repository, run `bash scripts/build-macos-capture.sh`. It builds the shared macOS helper from Core. Select its
executable in source settings. Microphone/system discovery and permissions are
source capabilities. CoreAudio capture uses a shared clock for selected tracks.
Hardware acceptance and synthetic/helper tests are recorded separately.

## Interfaces and access

TUI/CLI are client plugins; MCP/HTTP/Web are server plugins. Choose them with
`interfaces use`, `interfaces enable` or `interfaces disable` on the launcher.
The default profile enables TUI and CLI. HTTP can be switched immediately from
connected settings without restarting the engine or disconnecting those clients.
Other interface choices apply at server restart. HTTP-only and MCP-only modes
are supported.

Public HTTP uses `/api/v1`, the client bridge `/client/v1`, MCP `/mcp` and managed
binary transfers `/transfers/v1`. Web is an independent Blazor server plugin.
It uses HttpOnly/SameSite cookies and CSRF/origin checks. Public HTTP can be off
while Web, TUI and CLI continue to work. The server listens on loopback.

The shared server operation catalog is available through all connected
interfaces. Operations declare input/output schemas, permissions, confirmation
and revision requirements. Embedded callers and local TUI use `HostControlService` from `Sonatry.Net.Host`,
which owns the same built-in and plugin operation catalog, configuration/reload
and job lifetime. Server adapters add authentication and managed file transfers;
they reuse the shared application handlers. File imports/downloads remain
owned by their host. MCP control additionally requires `--mcp-control` at startup;
[client setup is documented here](MCP.md).

## Legacy data and verification

[LegacyImport](tools/Sonatry.LegacyImport/README.md) imports an explicit copy of a
schema-5 archive into a new destination. It verifies text, revisions, source
links, artifacts, notes/tasks and every PCM byte before publication. Missing
historical source revisions fail explicitly; the importer invents no text.
Startup never automatically converts the user's old archive.

With the same libraries and fixtures, run the native integration checks from this repository.

```sh
dotnet run --project tests/Sonatry.Server.Verification -c Release --no-build -- .. --native
```

`SONATRY_STATS_PLUGIN` can point to the built statistics example bundle to
include external .NET plugin assertions. Set `SONATRY_VERIFY_URL` to an unused
loopback port. The verification creates its own configuration/archive and checks
real Whisper, independent cancellation, binary audio persistence, meter data,
observer cleanup, shared clients, MCP/Web, restart and interface switching.

Managed DSP-specific tests were retired with that engine. Native contracts are
verified in `Sonatry.Core`; native storage in `Sonatry.Data`; this repository
retains application, permission/security, Notes and UI tests plus the native
integration runner. Full-call performance, additional operating systems, paid
LLM calls and a real Claude client are separate acceptance results.

See the [changelog](CHANGELOG.md) for API changes and migration notes.

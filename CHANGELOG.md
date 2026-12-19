# Changelog

## 0.2.0-alpha.1 (unreleased)

- The server uses Rust Core and Data through the .NET bindings. Build with the matching Net and Plugins checkouts.
- Server and NoteTaker share the embedded host and plugin catalog. Rebuild external .NET plugins for API 3.
- Use a separate state directory. The new storage engine rejects legacy databases. [Import a schema-5 copy](tools/Sonatry.LegacyImport/README.md) into a fresh archive.
- Model files and credentials stay outside the checkout. [Build and test the server](README.md#build-and-run).

The following entries describe the [earlier .NET implementation](https://github.com/ToxaKZ/Sonatry/blob/HEAD/LEGACY.md).

## 0.1.0-alpha.2 — unreleased

Plugin API 2 records which instance owns each extension and separates plugin contracts from session runtime classes. External API 1 plugins must be rebuilt.

- Packages declare host, server, client or TUI roles. Interface IDs and enablement are extensible. The loader discovers disabled server and client interfaces without executing their assemblies. TUI loads native extensions from its own plugin directory and shares its widget types with them.
- Session readers and observers use contracts in Abstractions. The loader no longer shares Core/Application as mandatory plugin contracts.
- Graphs declare named outputs. The selected transcript output updates the session; other outputs publish separate events. Legacy profiles retain their previous output selection.
- One operation catalog executes both current handlers and legacy session queries. CLI and MCP aliases retain existing names and use the same validation.
- Artifact storage can be selected independently from the archive. Notes transactions have a separate contract, and analysis/task commits remain atomic.
- SQLite schema 5 distinguishes artifact ownership rows from archived meetings. Removing derived results preserves original transcripts and notes.

Configuration remains schema 1 and reads legacy interface flags. SQLite schemas 1–4 migrate to 5; back up the database and retained audio before upgrading. An older host cannot reopen a schema 5 database. Local packages use the new alpha.2 version to avoid reusing alpha.1 binaries from NuGet caches.

## 0.1.0-alpha.1 — unreleased

First local release candidate for the modular .NET platform, Sonatry Notes,
standalone server, CLI, TUI, HTTP, MCP and Web interfaces. The project uses MIT;
models and third-party dependencies retain their own licenses.

- Local Whisper and Parakeet ASR, fixed/Energy/Silero segmentation, independent
  sessions, configurable processing graphs and excerpt comparison.
- Embedded libraries and independently selectable server/client interfaces.
- External plugins loaded from a folder or registered through NuGet, with
  capability-based selection and bundle-change detection.
- Shared operations, plugin-defined settings and data-based workspace tabs,
  commands, inspector sections and segment annotations in TUI and Web.
- SQLite archive, evidence-linked task proposals, notes, summaries and translation.
- Ordered runtime shutdown, session-scoped cancellation and bounded completed
  session retention without deleting archived meetings.
- Revision checks for shared edits, atomic analysis/task commits and scoped
  artifact queries. Optional observer failures are reported separately.
- Revocable Web sessions and consistent destructive-action confirmation.

### Upgrade notes

SQLite schema 3 migrates to 4 automatically; back up a working archive and audio
before updating. Configuration remains schema 1. Clients editing notes, drafts,
goals or a full configuration must supply the revision they read. Destructive
typed HTTP calls require explicit confirmation. Rebuild external plugins against
this alpha's contracts before replacing an existing bundle; replacement requires
a host restart.

### Verification limits

macOS ARM64 is the current local verification platform. Hardware capture and OS
permission acceptance, an actual Claude MCP session, paid OpenAI calls, native
graphical UI and external automation connectors are separate acceptance work.
No public package or release has been published.

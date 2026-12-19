# Changelog

## 0.2.0-alpha.1 (unreleased)

- The server uses Rust Core and Data through the .NET bindings. Build with the matching Net and Plugins checkouts.
- Server and NoteTaker share the embedded host and plugin catalog. Rebuild external .NET plugins for API 3.
- Use a separate state directory. The new storage engine rejects legacy databases. [Import a schema-5 copy](tools/Sonatry.LegacyImport/README.md) into a fresh archive.
- Model files and credentials stay outside the checkout. [Build and test the server](README.md#build-and-run).

# Changelog

## 0.2.0-alpha.1 (unreleased)

- The server uses Rust Core and Data through the .NET bindings. Build with the matching Net and Plugins checkouts.
- Server and NoteTaker share the embedded host and plugin catalog. Rebuild external .NET plugins for API 3.
- Give each host its own state directory. The storage engine rejects incompatible databases.
- Model files and credentials stay outside the checkout. [Build and test the server](README.md#build-and-run).

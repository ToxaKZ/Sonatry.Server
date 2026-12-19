# Legacy archive import

Imports a **copied Sonatry .NET SQLite schema 5 archive** into a new Rust Data
archive. This is an explicit command. Server startup never migrates the old file.
The importer uses SQLite only to read a private snapshot of the legacy copy;
all destination writes, search indexes and PCM storage use the native Data API.

## Run

Build the Sonatry.Data native library and use .NET SDK 10. Stop the old host before
making your database/audio copy, or make a consistent SQLite backup. Supply copied
retained audio separately. Do not point `--audio-root` at the original recordings.

From the Sonatry.Server repository:

```sh
dotnet run --project tools/Sonatry.LegacyImport -- import \
  --source-copy /path/to/copy/meetings.db \
  --audio-root /path/to/copy/meetings.db.audio \
  --destination /path/to/new-archive \
  --notes-scope local \
  --native-data /path/to/libsonatry_data.dylib
```

Use the corresponding `.so` or `.dll` library on another platform. The library
must provide ABI 1 with `import.commit` (`store.info` capability `migration-import`).
`SONATRY_DATA_LIBRARY` can replace `--native-data`.

The destination directory must not exist. On success it contains `archive.db`,
`archive.db.audio/` and `import-report.json`. Configure the new server to use
`/path/to/new-archive/archive.db`. The report and command output contain counts,
a source database SHA-256 and verification status; transcript, notes, tasks,
provider content and credentials are not printed.

`--audio-root` is required when the source has retained-audio rows. Original paths
inside the legacy database are preserved as track metadata, then remapped to
`COPIED_AUDIO_ROOT/SESSION_ID/FILE_NAME.wav`. The importer opens only those copied
WAV files. Missing files and symbolic links fail the import. An archive without
audio rows does not need `--audio-root`.

## Preserved data and failure handling

The import retains session snapshots and the `artifactOnly` marker, track
metadata, current transcript text and revision numbers, all artifacts and their
scopes, provider metadata/content, primary/context source links, notes text and
CAS revisions, task proposals/user edits/statuses and CAS revisions, and audio
associated with the original session/track.

Legacy notes have no scope column. They become `sonatry.notes.text` documents in
`--notes-scope` (default `local`), keyed by session ID. Obligations become
`sonatry.notes.obligation` documents in their original scope. Artifact scopes are
preserved. Existing revisions are seeded through the explicit native import
operation; later edits use ordinary compare-and-swap.

Schema 5 stores only the current revision of each segment, note and obligation.
If a segment is at revision 3, the import stores that exact revision. Revisions
1–2 remain unavailable. It never invents historical text. If an artifact or task
references a missing exact revision, the entire import fails with
`missing_source_revision`. The source copy remains available for inspection.
Timestamps that cannot be represented exactly in native microseconds fail with
`unsupported_time_precision`; they are not silently rounded. Invalid payloads or
values outside the native schema's limits also fail explicitly.

The command builds a private staging directory beside the destination, verifies
every imported item and every PCM byte, closes/reopens the native store and
verifies again. Only then does it rename the directory into place. A handled
failure removes the owned stage and leaves the destination absent. Existing
destinations are never overwritten. An abrupt process/OS interruption can leave
an unpublished `.sonatry-import-*` staging directory; it is not a usable completed
import. The original archive and supplied copy are never updated.

## Reproduce the verification

```sh
dotnet run --project tools/Sonatry.LegacyImport.Verification -- \
  /tmp/sonatry-import-verification /path/to/libsonatry_data.dylib
```

Choose a fresh work directory. The verification creates its own synthetic schema
5 original and copy, plus copied PCM16 audio. It checks revision 3 without fake
history, exact primary/context links, artifact scopes/latest ordering, notes
revision 6, reviewed tasks, post-import CAS, FTS and audio. It also rejects missing
history and a late corrupt-WAV failure, checking that neither publishes a partial
destination and that source database bytes remain unchanged. Personal archives
are not needed. Large-archive memory/performance and crash fault injection are
not covered by this check.

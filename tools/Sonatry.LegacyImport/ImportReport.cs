namespace Sonatry.LegacyImport;

public sealed record ImportReport(int FormatVersion, int SourceSchemaVersion, int DataSchemaVersion,
    string SourceSha256, int Sessions, int Segments, int Artifacts, int Notes, int Obligations, int AudioTracks,
    long UnavailableHistoricalSegmentRevisions, bool Verified);

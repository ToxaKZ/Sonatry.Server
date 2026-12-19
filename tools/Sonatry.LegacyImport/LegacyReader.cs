using Microsoft.Data.Sqlite;

namespace Sonatry.LegacyImport;

internal static class LegacyReader
{
    internal static LegacyArchive ReadSnapshot(string sourceCopy, string snapshot, string? audioRoot)
    {
        if (!File.Exists(sourceCopy) || new FileInfo(sourceCopy).LinkTarget is not null)
            throw new ImportException("invalid_source_copy", "Provide an existing copied database file, without symbolic links.");
        using (var source = Open(sourceCopy, SqliteOpenMode.ReadOnly))
        using (var target = Open(snapshot, SqliteOpenMode.ReadWriteCreate))
            source.BackupDatabase(target);
        using var connection = Open(snapshot, SqliteOpenMode.ReadOnly);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(command.ExecuteScalar()) != 5)
            throw new ImportException("unsupported_legacy_schema", "This importer requires a copied legacy Sonatry schema 5 archive.");
        command.CommandText = "PRAGMA quick_check;";
        if (!string.Equals(command.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
            throw new ImportException("invalid_legacy_database", "The copied legacy database failed its integrity check.");
        command.CommandText = "PRAGMA foreign_key_check;";
        using (var reader = command.ExecuteReader())
            if (reader.Read()) throw new ImportException("invalid_legacy_relations", "The copied legacy database has invalid foreign keys.");

        var sessions = Rows(connection, "SELECT id,snapshot,artifact_only FROM sessions ORDER BY created,id;", reader =>
        {
            var value = ImportJson.Read<SessionSnapshot>(reader.GetString(1));
            if (value.Id != Guid.Parse(reader.GetString(0))) throw Mismatch();
            return new LegacySession(value, reader.GetInt32(2) != 0);
        });
        var segments = Rows(connection, "SELECT id,session_id,track,start_ticks,revision,json,text FROM segments ORDER BY session_id,start_ticks,track,id;", reader =>
        {
            var value = ImportJson.Read<TranscriptSegment>(reader.GetString(5));
            if (value.SegmentId != Guid.Parse(reader.GetString(0)) || value.SessionId != Guid.Parse(reader.GetString(1)) ||
                value.TrackId != reader.GetString(2) || value.Start.Ticks != reader.GetInt64(3) ||
                value.Revision != reader.GetInt32(4) || value.Text != reader.GetString(6)) throw Mismatch();
            return value;
        });
        var artifacts = Rows(connection, "SELECT id,session_id,scope,kind,version,json FROM artifacts ORDER BY rowid;", reader =>
        {
            var value = ImportJson.Read<DerivedArtifact>(reader.GetString(5));
            if (value.Id != Guid.Parse(reader.GetString(0)) || value.SessionId != Guid.Parse(reader.GetString(1)) ||
                value.ScopeId != reader.GetString(2) || value.Kind != reader.GetString(3) || value.Version != reader.GetInt32(4)) throw Mismatch();
            return value;
        });
        var obligations = Rows(connection, "SELECT id,session_id,scope,revision,json FROM obligations ORDER BY id;", reader =>
        {
            var value = ImportJson.Read<Obligation>(reader.GetString(4));
            if (value.Id != Guid.Parse(reader.GetString(0)) || value.SessionId != Guid.Parse(reader.GetString(1)) ||
                value.ScopeId != reader.GetString(2) || value.Revision != reader.GetInt32(3)) throw Mismatch();
            return value;
        });
        var notes = Rows(connection, "SELECT session_id,text,revision FROM notes ORDER BY session_id;",
            reader => new LegacyNotes(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetInt32(2)));
        var audio = Rows(connection, "SELECT session_id,track,path FROM audio ORDER BY session_id,track;", reader =>
        {
            var session = Guid.Parse(reader.GetString(0));
            var legacyPath = reader.GetString(2);
            var fileName = Path.GetFileName(legacyPath.Replace('\\', '/'));
            if (audioRoot is null) throw new ImportException("audio_copy_required", "The archive has audio links; provide --audio-root pointing to copied retained audio.");
            if (!Guid.TryParse(Path.GetFileNameWithoutExtension(fileName), out _) || !string.Equals(Path.GetExtension(fileName), ".wav", StringComparison.OrdinalIgnoreCase))
                throw new ImportException("invalid_legacy_audio_link", "An audio link does not match the legacy retained-audio layout.");
            var directory = Path.Combine(audioRoot, session.ToString());
            var copy = Path.Combine(directory, fileName);
            if (new DirectoryInfo(audioRoot).LinkTarget is not null || new DirectoryInfo(directory).LinkTarget is not null ||
                !File.Exists(copy) || new FileInfo(copy).LinkTarget is not null)
                throw new ImportException("missing_audio_copy", "A retained WAV is missing from the supplied copied audio root, or is a symbolic link.");
            return new LegacyAudio(session, reader.GetString(1), legacyPath, copy);
        });
        ValidateSourceIndex(connection, artifacts);
        var archive = new LegacyArchive(sessions, segments, artifacts, obligations, notes, audio);
        LegacyValidation.Validate(archive);
        return archive;
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = path, Mode = mode, Pooling = false }.ToString());
        try { connection.Open(); return connection; }
        catch { connection.Dispose(); throw; }
    }

    private static List<T> Rows<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> read)
    {
        using var command = connection.CreateCommand(); command.CommandText = sql;
        using var reader = command.ExecuteReader(); var values = new List<T>();
        while (reader.Read()) values.Add(read(reader));
        return values;
    }

    private static void ValidateSourceIndex(SqliteConnection connection, IReadOnlyList<DerivedArtifact> artifacts)
    {
        var rows = Rows(connection, "SELECT artifact_id,ordinal,segment_id,revision FROM artifact_sources ORDER BY artifact_id,ordinal;",
            reader => (Id: Guid.Parse(reader.GetString(0)), Ordinal: reader.GetInt32(1), Source: new SourceReference(Guid.Parse(reader.GetString(2)), reader.GetInt32(3))));
        var indexed = rows.GroupBy(row => row.Id).ToDictionary(group => group.Key, group => group.ToArray());
        foreach (var artifact in artifacts)
        {
            var links = indexed.GetValueOrDefault(artifact.Id) ?? [];
            if (links.Length != artifact.Sources.Count || links.Where((row, index) => row.Ordinal != index || row.Source != artifact.Sources[index]).Any()) throw Mismatch();
        }
    }

    private static ImportException Mismatch() => new("inconsistent_legacy_payload", "A legacy row and its stored JSON/source index disagree.");
}

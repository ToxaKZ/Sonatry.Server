using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Sonatry.LegacyImport.Verification;

internal sealed class SyntheticArchive
{
    internal string Original { get; }
    internal string Copy { get; }
    internal string AudioRoot { get; }
    internal string AudioFile { get; }
    internal Guid SessionId { get; } = Guid.NewGuid();
    internal Guid SegmentId { get; } = Guid.NewGuid();
    internal Guid ContextId { get; } = Guid.NewGuid();
    internal Guid TaskId { get; } = Guid.NewGuid();
    internal Guid LatestArtifactId { get; } = Guid.NewGuid();
    internal string SourceHash { get; }
    internal string AnalysisSourceHash { get; }

    internal SyntheticArchive(string root, bool missingSource = false, bool invalidAudio = false, bool subMicrosecond = false)
    {
        Directory.CreateDirectory(root);
        Original = Path.Combine(root, "original.db"); Copy = Path.Combine(root, "source-copy.db");
        AudioRoot = Path.Combine(root, "copied-audio");
        var file = Guid.NewGuid() + ".wav";
        var originalAudio = Path.Combine(root, "original-audio", SessionId.ToString(), file);
        AudioFile = Path.Combine(AudioRoot, SessionId.ToString(), file);
        Directory.CreateDirectory(Path.GetDirectoryName(originalAudio)!); Directory.CreateDirectory(Path.GetDirectoryName(AudioFile)!);
        WriteWav(originalAudio); File.Copy(originalAudio, AudioFile);
        if (invalidAudio) File.WriteAllBytes(AudioFile, [1, 2, 3]);
        var created = new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Original, Pooling = false }.ToString()))
        {
            connection.Open(); using var schema = connection.CreateCommand(); schema.CommandText = Schema; schema.ExecuteNonQuery();
            var snapshot = new SessionSnapshot(SessionId, "Public synthetic meeting", SessionState.Completed, new(),
                [new("meeting", "wav", "synthetic.wav")], created, created.AddSeconds(2), 4, 2, null);
            var artifactSession = Guid.NewGuid();
            Insert(connection, "INSERT INTO sessions VALUES($id,$json,'Completed',$created,0);", ("$id", SessionId.ToString()), ("$json", JsonSerializer.Serialize(snapshot)), ("$created", created.ToString("O")));
            Insert(connection, "INSERT INTO sessions VALUES($id,$json,'Completed',$created,1);", ("$id", artifactSession.ToString()),
                ("$json", JsonSerializer.Serialize(snapshot with { Id = artifactSession, Tracks = [], SegmentCount = 0 })), ("$created", created.ToString("O")));
            var first = new TranscriptSegment(SegmentId, SessionId, "meeting", subMicrosecond ? TimeSpan.FromTicks(5) : TimeSpan.Zero, TimeSpan.FromSeconds(1), "Public synthetic task: write documentation.", "en", Revision: 3);
            var context = new TranscriptSegment(ContextId, SessionId, "meeting", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), "Public synthetic context.", "en");
            AnalysisSourceHash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { first, context }.OrderBy(segment => segment.SegmentId))));
            foreach (var segment in new[] { first, context })
                Insert(connection, "INSERT INTO segments VALUES($id,$session,$track,$start,$revision,$json,$text);",
                    ("$id", segment.SegmentId.ToString()), ("$session", SessionId.ToString()), ("$track", segment.TrackId),
                    ("$start", segment.Start.Ticks), ("$revision", segment.Revision), ("$json", JsonSerializer.Serialize(segment)), ("$text", segment.Text));
            var source = new SourceReference(SegmentId, missingSource ? 2 : 3);
            var contextSource = new SourceReference(ContextId, 1);
            var translation = new DerivedArtifact(Guid.NewGuid(), SessionId, "project", "translation", 3, "synthetic-source",
                [source, contextSource], new("fixture", "none", true), created,
                JsonSerializer.SerializeToElement(new SegmentProcessingResult("Первый перевод", "ru", "translate", source, [contextSource], first.Start, first.End)));
            Artifact(connection, translation);
            Artifact(connection, translation with { Id = LatestArtifactId, Content = JsonSerializer.SerializeToElement(new SegmentProcessingResult("Последний перевод", "ru", "translate", source, [contextSource], first.Start, first.End)) });
            var analysis = new MeetingAnalysisContent("Synthetic summary", [new("Review the documentation", [new(SegmentId, 3)])],
                [new("Write documentation", [new(SegmentId, 3)], "Tester", null)], [], "Synthetic follow-up", [], []);
            Artifact(connection, new(Guid.NewGuid(), SessionId, "project", "meeting-analysis", 7, AnalysisSourceHash, [new(SegmentId, 3), contextSource],
                new("fixture", "none", true), created, JsonSerializer.SerializeToElement(analysis)));
            Artifact(connection, translation with { Id = Guid.NewGuid(), ScopeId = "other" });
            var task = new Obligation(TaskId, SessionId, "project", "Reviewed task", "Original proposal", [new(SegmentId, 3)], "Tester", null,
                "confirmed", true, 4, "fixture-external") { ReviewedProposalKey = "fixture-key" };
            Insert(connection, "INSERT INTO obligations VALUES($id,$session,$scope,$revision,$json);", ("$id", TaskId.ToString()),
                ("$session", SessionId.ToString()), ("$scope", task.ScopeId), ("$revision", task.Revision), ("$json", JsonSerializer.Serialize(task)));
            var rejected = task with { Id = Guid.NewGuid(), ScopeId = "other", Revision = 2, Status = "dismissed" };
            Insert(connection, "INSERT INTO obligations VALUES($id,$session,$scope,$revision,$json);", ("$id", rejected.Id.ToString()),
                ("$session", SessionId.ToString()), ("$scope", rejected.ScopeId), ("$revision", rejected.Revision), ("$json", JsonSerializer.Serialize(rejected)));
            Insert(connection, "INSERT INTO notes VALUES($session,$text,6);", ("$session", SessionId.ToString()), ("$text", "Synthetic notes revision six"));
            Insert(connection, "INSERT INTO audio VALUES($session,'meeting',$path);", ("$session", SessionId.ToString()), ("$path", originalAudio));
        }
        File.Copy(Original, Copy);
        File.Delete(originalAudio); // Import must use the explicitly supplied copied audio root.
        SourceHash = Hash(Copy);
    }

    internal static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexStringLower(SHA256.HashData(file)); }

    private static void Artifact(SqliteConnection connection, DerivedArtifact value)
    {
        Insert(connection, "INSERT INTO artifacts VALUES($id,$session,$scope,$kind,$version,$json);", ("$id", value.Id.ToString()),
            ("$session", value.SessionId.ToString()), ("$scope", value.ScopeId), ("$kind", value.Kind), ("$version", value.Version), ("$json", JsonSerializer.Serialize(value)));
        for (var index = 0; index < value.Sources.Count; index++)
            Insert(connection, "INSERT INTO artifact_sources VALUES($id,$ordinal,$segment,$revision);", ("$id", value.Id.ToString()),
                ("$ordinal", index), ("$segment", value.Sources[index].SegmentId.ToString()), ("$revision", value.Sources[index].Revision));
    }

    private static void Insert(SqliteConnection connection, string sql, params (string Name, object Value)[] values)
    {
        using var command = connection.CreateCommand(); command.CommandText = sql;
        foreach (var value in values) command.Parameters.AddWithValue(value.Name, value.Value);
        command.ExecuteNonQuery();
    }

    private static void WriteWav(string path)
    {
        using var file = File.Create(path); using var writer = new BinaryWriter(file, Encoding.ASCII);
        writer.Write("RIFF"u8); writer.Write(36 + 32000); writer.Write("WAVEfmt "u8); writer.Write(16);
        writer.Write((short)1); writer.Write((short)1); writer.Write(16000); writer.Write(32000); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(32000);
        for (var sample = 0; sample < 16000; sample++) writer.Write((short)(sample % 400 - 200));
    }

    private const string Schema = """
        PRAGMA foreign_keys=ON;
        CREATE TABLE sessions(id TEXT PRIMARY KEY,snapshot TEXT NOT NULL,state TEXT NOT NULL,created TEXT NOT NULL,artifact_only INTEGER NOT NULL DEFAULT 0);
        CREATE TABLE segments(id TEXT PRIMARY KEY,session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,track TEXT NOT NULL,start_ticks INTEGER NOT NULL,revision INTEGER NOT NULL,json TEXT NOT NULL,text TEXT NOT NULL);
        CREATE INDEX segments_session ON segments(session_id,start_ticks);
        CREATE VIRTUAL TABLE segments_fts USING fts5(text,content='segments',content_rowid='rowid',tokenize='unicode61');
        CREATE TRIGGER segments_ai AFTER INSERT ON segments BEGIN INSERT INTO segments_fts(rowid,text) VALUES(new.rowid,new.text); END;
        CREATE TRIGGER segments_ad AFTER DELETE ON segments BEGIN INSERT INTO segments_fts(segments_fts,rowid,text) VALUES('delete',old.rowid,old.text); END;
        CREATE TRIGGER segments_au AFTER UPDATE ON segments BEGIN INSERT INTO segments_fts(segments_fts,rowid,text) VALUES('delete',old.rowid,old.text); INSERT INTO segments_fts(rowid,text) VALUES(new.rowid,new.text); END;
        CREATE TABLE notes(session_id TEXT PRIMARY KEY REFERENCES sessions(id) ON DELETE CASCADE,text TEXT NOT NULL,revision INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE audio(session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,track TEXT NOT NULL,path TEXT NOT NULL,PRIMARY KEY(session_id,track));
        CREATE TABLE artifacts(id TEXT PRIMARY KEY,session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,scope TEXT NOT NULL,kind TEXT NOT NULL,version INTEGER NOT NULL,json TEXT NOT NULL);
        CREATE INDEX artifacts_session ON artifacts(session_id,kind,version DESC);
        CREATE INDEX artifacts_scope_session ON artifacts(scope,session_id,kind,version DESC);
        CREATE TABLE artifact_sources(artifact_id TEXT NOT NULL REFERENCES artifacts(id) ON DELETE CASCADE,ordinal INTEGER NOT NULL,segment_id TEXT NOT NULL,revision INTEGER NOT NULL,PRIMARY KEY(artifact_id,ordinal));
        CREATE INDEX artifact_sources_reference ON artifact_sources(segment_id,revision,ordinal,artifact_id);
        CREATE TABLE obligations(id TEXT PRIMARY KEY,session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,scope TEXT NOT NULL,revision INTEGER NOT NULL,json TEXT NOT NULL);
        CREATE INDEX obligations_scope ON obligations(scope,session_id,id);
        PRAGMA user_version=5;
        """;
}

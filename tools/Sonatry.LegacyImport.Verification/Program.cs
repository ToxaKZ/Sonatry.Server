using System.Text.Json;
using Sonatry.Data.Net;

namespace Sonatry.LegacyImport.Verification;

internal static class Program
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static int checks;

    private static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Usage: verification WORK_DIRECTORY NATIVE_DATA_LIBRARY");
        var root = Path.GetFullPath(args[0]); var native = Path.GetFullPath(args[1]); Directory.CreateDirectory(root);
        var valid = new SyntheticArchive(Path.Combine(root, "valid"));
        var destination = Path.Combine(root, "imported");
        var options = new ImportOptions(valid.Copy, destination, AudioRoot: valid.AudioRoot, NativeData: native);
        var report = ArchiveImporter.Import(options);
        Check(report.Verified && report.Sessions == 2 && report.Segments == 2 && report.Artifacts == 4 && report.Notes == 1 && report.Obligations == 2 && report.AudioTracks == 1, "Import counts");
        Check(report.UnavailableHistoricalSegmentRevisions == 2, "Known legacy history gap");
        Check(SyntheticArchive.Hash(valid.Copy) == valid.SourceHash && SyntheticArchive.Hash(valid.Original) == valid.SourceHash, "Unchanged original and source copy");
        using (var store = DataStore.Open(Path.Combine(destination, "archive.db"), Path.Combine(destination, "archive.db.audio"), native))
        {
            Check(store.GetSegment(valid.SessionId, valid.SegmentId).GetProperty("revision").GetInt32() == 3, "Preserved current revision");
            ExpectData("not_found", () => store.GetSegment(valid.SessionId, valid.SegmentId, 1));
            Check(store.Search("synthetic", valid.SessionId).GetProperty("items").GetArrayLength() == 2, "Rebuilt FTS");
            var primary = store.ListArtifacts("project", valid.SessionId, "translation", [new(valid.SegmentId, 3)]).GetProperty("items");
            Check(primary.GetArrayLength() == 1 && primary[0].GetProperty("id").GetGuid() == valid.LatestArtifactId, "Latest exact primary result");
            Check(store.ListArtifacts("project", valid.SessionId, "translation", [new(valid.ContextId, 1)]).GetProperty("items").GetArrayLength() == 0, "Context-only exclusion");
            Check(store.ListArtifacts("other", valid.SessionId, "translation").GetProperty("items").GetArrayLength() == 1, "Preserved artifact scope");
            var importedSegments = store.ListSegments(valid.SessionId).GetProperty("items").EnumerateArray().Select(value => value.Deserialize<DataSegment>(Json)!)
                .Select(value => new TranscriptSegment(value.SegmentId, value.SessionId, value.TrackId, TimeSpan.FromTicks(checked(value.StartUs * 10)),
                    TimeSpan.FromTicks(checked(value.EndUs * 10)), value.Text, value.Language, value.SpeakerId, value.Revision, value.IsFinal));
            var analysisHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(importedSegments.OrderBy(value => value.SegmentId))));
            Check(analysisHash == valid.AnalysisSourceHash && store.LatestArtifact(valid.SessionId, "project", "meeting-analysis").GetProperty("sourceHash").GetString() == analysisHash, "Meeting analysis SourceHash remains current after exact import");
            var notes = store.GetDocument(valid.SessionId.ToString(), "sonatry.notes.text", "local");
            Check(notes.GetProperty("revision").GetInt32() == 6, "Preserved notes CAS revision");
            var task = store.GetDocument(valid.TaskId.ToString(), "sonatry.notes.obligation", "project");
            Check(task.GetProperty("revision").GetInt32() == 4 && task.GetProperty("payload").GetProperty("status").GetString() == "confirmed", "Preserved reviewed task and scope");
            store.Commit(new() { Documents = [new(new(valid.SessionId.ToString(), "sonatry.notes.text", "local", 7, JsonSerializer.SerializeToElement("Updated notes"), valid.SessionId), 6)] });
            ExpectData("revision_conflict", () => store.Commit(new() { Documents = [new(new(valid.SessionId.ToString(), "sonatry.notes.text", "local", 8, JsonSerializer.SerializeToElement("Stale"), valid.SessionId), 6)] }));
            var audio = store.AudioInfo(valid.SessionId, "meeting");
            Check(audio.GetProperty("frameCount").GetUInt64() == 16000 && audio.GetProperty("byteLength").GetUInt64() == 32000, "Retained PCM linked to original track");
            var pcm = new byte[6]; var expected = new byte[6];
            for (var index = 0; index < 3; index++) System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(expected.AsSpan(index * 2, 2), (short)(100 + index - 200));
            store.ReadAudio(valid.SessionId, "meeting", 100, 3, pcm);
            Check(pcm.AsSpan().SequenceEqual(expected), "PCM remains readable after atomic relocation");
        }
        ExpectImport("destination_exists", () => ArchiveImporter.Import(options));
        var missing = new SyntheticArchive(Path.Combine(root, "missing-source"), missingSource: true);
        var missingDestination = Path.Combine(root, "missing-result");
        ExpectImport("missing_source_revision", () => ArchiveImporter.Import(new(missing.Copy, missingDestination, AudioRoot: missing.AudioRoot, NativeData: native)));
        Check(!Directory.Exists(missingDestination) && SyntheticArchive.Hash(missing.Copy) == missing.SourceHash, "Missing-reference failure publishes nothing");
        var badAudio = new SyntheticArchive(Path.Combine(root, "bad-audio"), invalidAudio: true);
        var failedDestination = Path.Combine(root, "failed-result");
        ExpectData("invalid_audio", () => ArchiveImporter.Import(new(badAudio.Copy, failedDestination, AudioRoot: badAudio.AudioRoot, NativeData: native)));
        Check(!Directory.Exists(failedDestination) && SyntheticArchive.Hash(badAudio.Copy) == badAudio.SourceHash, "Late failure rolls back staged database and audio");
        var halfMicrosecond = new SyntheticArchive(Path.Combine(root, "half-us"), subMicrosecond: true);
        var halfDestination = Path.Combine(root, "half-result");
        ExpectImport("unsupported_time_precision", () => ArchiveImporter.Import(new(halfMicrosecond.Copy, halfDestination, AudioRoot: halfMicrosecond.AudioRoot, NativeData: native)));
        Check(!Directory.Exists(halfDestination) && SyntheticArchive.Hash(halfMicrosecond.Copy) == halfMicrosecond.SourceHash, "Half-microsecond source is rejected without changing SourceHash or publishing rounded text");
        Check(!Directory.EnumerateDirectories(root, ".sonatry-import-*", SearchOption.TopDirectoryOnly).Any(), "Failure cleans owned staging directories");
        Console.WriteLine(JsonSerializer.Serialize(new { passed = true, checks, import = report, missingSourceRejected = true, lateFailureRolledBack = true }, Json));
        return 0;
    }

    private static void Check(bool condition, string name) { if (!condition) throw new InvalidOperationException("Verification failed: " + name); checks++; }
    private static void ExpectData(string code, Action action)
    { try { action(); } catch (DataException error) when (error.Code == code) { checks++; return; } throw new InvalidOperationException("Expected native error: " + code); }
    private static void ExpectImport(string code, Action action)
    { try { action(); } catch (ImportException error) when (error.Code == code) { checks++; return; } throw new InvalidOperationException("Expected import error: " + code); }
}

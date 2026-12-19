using System.Text.Json;
using System.Text.Json.Nodes;
using Sonatry.Data.Net;

namespace Sonatry.LegacyImport;

internal static class ImportVerification
{
    internal static void Verify(DataStore store, LegacyArchive archive, string notesScope)
    {
        if (Pages((offset, limit) => store.ListSessions(offset, limit)).Count() != archive.Sessions.Count) throw Failed();
        foreach (var session in archive.Sessions)
        {
            var value = store.GetSession(session.Snapshot.Id);
            if (value.GetProperty("metadata").GetProperty("artifactOnly").GetBoolean() != session.ArtifactOnly ||
                !Equal(JsonSerializer.SerializeToElement(session.Snapshot, ImportJson.Options), value.GetProperty("metadata").GetProperty("snapshot"))) throw Failed();
            if (store.ListTracks(session.Snapshot.Id).GetArrayLength() != session.Snapshot.Tracks.Count) throw Failed();
            if (Pages((offset, limit) => store.ListSegments(session.Snapshot.Id, offset, limit)).Count() != archive.Segments.Count(segment => segment.SessionId == session.Snapshot.Id)) throw Failed();
        }
        foreach (var segment in archive.Segments)
        {
            var actual = store.GetSegment(segment.SessionId, segment.SegmentId, segment.Revision).Deserialize<DataSegment>(ImportJson.Options);
            if (actual != NativeWriter.ToData(segment)) throw Failed();
        }
        foreach (var group in archive.Artifacts.GroupBy(value => value.ScopeId))
        {
            var actual = Pages((offset, limit) => store.ListArtifacts(group.Key, offset: offset, limit: limit)).ToArray();
            if (actual.Length != group.Count()) throw Failed();
            foreach (var artifact in group)
            {
                var value = actual.SingleOrDefault(value => value.GetProperty("id").GetGuid() == artifact.Id);
                if (value.ValueKind == JsonValueKind.Undefined) throw Failed();
                var imported = value.Deserialize<DataArtifact>(ImportJson.Options)!;
                var expected = NativeWriter.ToData(artifact);
                if (imported.Id != expected.Id || imported.SessionId != expected.SessionId || imported.ScopeId != expected.ScopeId ||
                    imported.Kind != expected.Kind || imported.Version != expected.Version || imported.SourceHash != expected.SourceHash ||
                    imported.CreatedAt != expected.CreatedAt || imported.NeedsReview != expected.NeedsReview ||
                    !imported.Sources.SequenceEqual(expected.Sources) || !Equal(imported.Provider, expected.Provider) || !Equal(imported.Content, expected.Content)) throw Failed();
            }
        }
        foreach (var notes in archive.Notes)
        {
            var value = store.GetDocument(notes.SessionId.ToString(), NativeWriter.NotesKind, notesScope);
            if (value.GetProperty("revision").GetInt32() != notes.Revision || value.GetProperty("payload").GetString() != notes.Text) throw Failed();
        }
        foreach (var obligation in archive.Obligations)
        {
            var value = store.GetDocument(obligation.Id.ToString(), NativeWriter.ObligationsKind, obligation.ScopeId);
            if (value.GetProperty("revision").GetInt32() != obligation.Revision ||
                !Equal(value.GetProperty("payload"), JsonSerializer.SerializeToElement(obligation, ImportJson.Options))) throw Failed();
        }
        foreach (var audio in archive.Audio) VerifyAudio(store, audio);
    }

    private static void VerifyAudio(DataStore store, LegacyAudio audio)
    {
        var track = store.ListTracks(audio.SessionId).EnumerateArray().Single(value => value.GetProperty("id").GetString() == audio.TrackId);
        if (track.GetProperty("metadata").GetProperty("legacyRetainedPath").GetString() != audio.LegacyPath) throw Failed();
        using var file = new FileStream(audio.CopyPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var data = WaveData.Read(file);
        var info = store.AudioInfo(audio.SessionId, audio.TrackId);
        var channels = info.GetProperty("channels").GetUInt32();
        var frames = info.GetProperty("frameCount").GetUInt64();
        if (channels is < 1 or > 8 || data.Length != (long)info.GetProperty("byteLength").GetUInt64() ||
            (ulong)data.Length != checked(frames * channels * 2)) throw Failed();
        file.Position = data.Offset;
        var frameBytes = checked((int)channels * 2);
        for (ulong start = 0; start < frames;)
        {
            var count = Math.Min(frames - start, (ulong)(1024 * 1024 / frameBytes));
            var buffer = new byte[checked((int)count * frameBytes)];
            var expected = new byte[buffer.Length]; file.ReadExactly(expected);
            var receipt = store.ReadAudio(audio.SessionId, audio.TrackId, start, count, buffer);
            if (receipt.GetProperty("byteLength").GetInt32() != buffer.Length || !buffer.AsSpan().SequenceEqual(expected)) throw Failed();
            start += count;
        }
    }

    private static IEnumerable<JsonElement> Pages(Func<int, int, JsonElement> read)
    {
        var offset = 0;
        while (true)
        {
            var page = read(offset, 100);
            foreach (var value in page.GetProperty("items").EnumerateArray()) yield return value;
            if (page.GetProperty("nextOffset").ValueKind == JsonValueKind.Null) yield break;
            offset = page.GetProperty("nextOffset").GetInt32();
        }
    }

    private static bool Equal(JsonElement a, JsonElement b) => JsonNode.DeepEquals(JsonNode.Parse(a.GetRawText()), JsonNode.Parse(b.GetRawText()));
    private static ImportException Failed() => new("import_verification_failed", "The imported data differs from the copied source; no destination was published.");
}

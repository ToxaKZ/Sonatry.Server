using System.Text.Json;
using System.Text.Json.Nodes;
using Sonatry.Data.Net;

namespace Sonatry.LegacyImport;

internal static class NativeWriter
{
    internal const string NotesKind = "sonatry.notes.text";
    internal const string ObligationsKind = "sonatry.notes.obligation";

    internal static void Write(DataStore store, LegacyArchive archive, string notesScope)
    {
        foreach (var session in archive.Sessions)
        {
            var snapshot = session.Snapshot;
            store.PutSession(new(snapshot.Id, snapshot.Title, snapshot.State.ToString().ToLowerInvariant(), snapshot.CreatedAt,
                snapshot.FinishedAt, JsonSerializer.SerializeToElement(new { snapshot, session.ArtifactOnly }, ImportJson.Options)), 0);
            foreach (var track in snapshot.Tracks)
            {
                var metadata = JsonSerializer.SerializeToNode(track, ImportJson.Options)!.AsObject();
                var audio = archive.Audio.FirstOrDefault(value => value.SessionId == snapshot.Id && value.TrackId == track.Id);
                if (audio is not null) metadata["legacyRetainedPath"] = audio.LegacyPath;
                store.PutTrack(new(snapshot.Id, track.Id, 16000, 1, track.Id, JsonSerializer.SerializeToElement(metadata)));
            }
        }
        foreach (var segment in archive.Segments)
            Seed(store, new() { Segments = [new(ToData(segment), 0)] });
        foreach (var artifact in archive.Artifacts)
            Seed(store, new() { Artifacts = [new(ToData(artifact))] });
        foreach (var notes in archive.Notes)
            Seed(store, new() { Documents = [new(new(notes.SessionId.ToString(), NotesKind, notesScope, notes.Revision,
                JsonSerializer.SerializeToElement(notes.Text), notes.SessionId))] });
        foreach (var obligation in archive.Obligations)
            Seed(store, new() { Documents = [new(new(obligation.Id.ToString(), ObligationsKind, obligation.ScopeId,
                obligation.Revision, JsonSerializer.SerializeToElement(obligation, ImportJson.Options), obligation.SessionId))] });
        foreach (var audio in archive.Audio) store.ImportAudio(audio.SessionId, audio.TrackId, audio.CopyPath);
    }

    private static void Seed(DataStore store, DataWriteBatch batch)
        => store.Invoke("import.commit", JsonSerializer.SerializeToNode(batch, ImportJson.Options)!.AsObject());

    internal static DataSegment ToData(TranscriptSegment value) => new(value.SegmentId, value.SessionId, value.TrackId,
        value.Start.Ticks / 10, value.End.Ticks / 10, value.Text, value.Language, value.Revision, value.IsFinal, value.SpeakerId);

    internal static DataArtifact ToData(DerivedArtifact value)
    {
        var segmentResult = value.Content.ValueKind == JsonValueKind.Object &&
            (value.Content.TryGetProperty("Source", out _) || value.Content.TryGetProperty("source", out _));
        return new(value.Id, value.SessionId, value.ScopeId, value.Kind, value.Version, value.SourceHash,
            value.Sources.Select((source, index) => new DataSourceReference(source.SegmentId, source.Revision,
                !segmentResult || index == 0 ? "primary" : "context")).ToArray(),
            JsonSerializer.SerializeToElement(value.Provider, ImportJson.Options), value.CreatedAt, value.Content, value.NeedsReview);
    }
}

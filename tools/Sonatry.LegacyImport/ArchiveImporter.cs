using System.Security.Cryptography;
using System.Text.Json;
using Sonatry.Data.Net;

namespace Sonatry.LegacyImport;

public static class ArchiveImporter
{
    public static ImportReport Import(ImportOptions options)
    {
        var source = Path.GetFullPath(options.SourceCopy);
        var destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Destination));
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new ImportException("destination_exists", "Choose a new destination directory; existing files are never overwritten.");
        if (!File.Exists(source) || new FileInfo(source).LinkTarget is not null)
            throw new ImportException("invalid_source_copy", "Provide an existing copied database file, without symbolic links.");
        var parent = Path.GetDirectoryName(destination) ?? throw new ImportException("invalid_destination", "A destination parent directory is required.");
        Directory.CreateDirectory(parent);
        var stage = Path.Combine(parent, ".sonatry-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var before = Hash(source);
            var legacy = LegacyReader.ReadSnapshot(source, Path.Combine(stage, "legacy-snapshot.db"), options.AudioRoot);
            var database = Path.Combine(stage, "archive.db");
            using (var store = DataStore.Open(database, database + ".audio", options.NativeData))
            {
                NativeWriter.Write(store, legacy, options.NotesScope);
                ImportVerification.Verify(store, legacy, options.NotesScope);
            }
            if (Hash(source) != before) throw new ImportException("source_copy_changed", "The source copy changed during import; no destination was published.");
            using (var reopened = DataStore.Open(database, database + ".audio", options.NativeData))
                ImportVerification.Verify(reopened, legacy, options.NotesScope);
            foreach (var file in Directory.EnumerateFiles(stage, "legacy-snapshot.db*")) File.Delete(file);
            var report = new ImportReport(1, 5, 1, before, legacy.Sessions.Count, legacy.Segments.Count, legacy.Artifacts.Count,
                legacy.Notes.Count, legacy.Obligations.Count, legacy.Audio.Count,
                legacy.Segments.Sum(segment => (long)segment.Revision - 1), true);
            File.WriteAllText(Path.Combine(stage, "import-report.json"), JsonSerializer.Serialize(report, ImportJson.Options));
            Directory.Move(stage, destination);
            return report;
        }
        catch
        {
            try { Directory.Delete(stage, recursive: true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { throw new ImportException("staging_cleanup_failed", "Import was not published, but its private staging directory could not be removed."); }
            throw;
        }
    }

    private static string Hash(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(file));
    }
}

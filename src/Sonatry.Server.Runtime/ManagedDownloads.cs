using System.Text.Json;
using Sonatry.Api;

namespace Sonatry.Server;

public sealed class ManagedDownloads(ServerOptions options, ServerWorkspace workspace)
{
    public const long MaximumBytes = 100L * 1024 * 1024;
    private readonly string directory = Path.Combine(Path.GetDirectoryName(options.ConfigurationPath)!, "downloads");
    private readonly SemaphoreSlim writer = new(1, 1);

    public async Task<DownloadReceipt> SaveAsync(Guid sessionId, string fileName, string contentType, Stream source, CancellationToken token = default)
    {
        await writer.WaitAsync(token);
        var id = Guid.NewGuid();
        var path = Path.Combine(directory, id.ToString("N") + ".bin");
        var metadata = Path.Combine(directory, id.ToString("N") + ".json");
        try
        {
            SafePath(directory);
            Directory.CreateDirectory(directory);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var existing = new DirectoryInfo(directory).GetFiles("*.bin");
            if (Directory.GetFiles(directory, "*.json").Length >= 1024 || existing.Sum(f => f.Length) >= 1024L * 1024 * 1024)
                throw new ServerException("download_quota", "Downloads reached the 1 GiB/1024-file limit.", 409);
            var available = Math.Min(MaximumBytes, 1024L * 1024 * 1024 - existing.Sum(f => f.Length));
            long bytes = 0;
            var fileOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.Asynchronous };
            if (!OperatingSystem.IsWindows()) fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var output = new FileStream(path, fileOptions))
            {
                var buffer = new byte[65536]; int count;
                while ((count = await source.ReadAsync(buffer, token)) != 0)
                {
                    bytes += count;
                    if (bytes > available) throw new ServerException("download_too_large", "The download exceeds its 100 MiB limit or the remaining quota.", 413);
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                }
            }
            var name = Path.GetFileName(fileName);
            if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(char.IsControl)) throw new ArgumentException("Invalid download name.");
            var entry = new ManagedDownloadEntry(id, sessionId, name, contentType, bytes);
            WriteMetadata(metadata, entry);
            return Receipt(entry);
        }
        catch
        {
            File.Delete(path); File.Delete(metadata);
            throw;
        }
        finally { writer.Release(); }
    }

    public DownloadFile Get(AccessIdentity actor, Guid id)
    {
        actor.Require("read");
        SafePath(directory);
        var metadata = Path.Combine(directory, id.ToString("N") + ".json");
        var path = Path.Combine(directory, id.ToString("N") + ".bin");
        SafePath(metadata); SafePath(path);
        if (!File.Exists(metadata) || new FileInfo(metadata).Length > 8192)
            throw new SonatryException("not_found", "Download not found.");
        ManagedDownloadEntry entry;
        try
        {
            entry = JsonSerializer.Deserialize<ManagedDownloadEntry>(File.ReadAllText(metadata), ApiJson.Options)
                ?? throw new SonatryException("not_found", "Download not found.");
        }
        catch (JsonException error) { throw new SonatryException("not_found", "Download metadata is incomplete. Create the export again.", error); }
        if (entry.Id != id) throw new SonatryException("not_found", "Download is incomplete.");
        path = workspace.Use(r =>
        {
            _ = r.Archive.Get(entry.SessionId);
            return entry.TrackId is null ? path : r.Archive.GetAudio(entry.SessionId).FirstOrDefault(a => a.TrackId == entry.TrackId)?.Path
                ?? throw new SonatryException("not_found", "Retained audio not found.");
        });
        SafePath(path);
        if (!File.Exists(path) || new FileInfo(path).Length != entry.Length) throw new SonatryException("not_found", "Download is incomplete.");
        return new(path, Receipt(entry));
    }

    public async Task<DownloadReceipt> RegisterAudioAsync(AccessIdentity actor, Guid sessionId, string trackId, CancellationToken token = default)
    {
        actor.Require("read");
        await writer.WaitAsync(token);
        try
        {
            var audio = workspace.Use(r => r.Archive.GetAudio(sessionId).FirstOrDefault(a => a.TrackId == trackId)
                ?? throw new SonatryException("not_found", "Retained audio not found."));
            SafePath(directory); SafePath(audio.Path);
            Directory.CreateDirectory(directory);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if (Directory.GetFiles(directory, "*.json").Length >= 1024) throw new ServerException("download_quota", "Downloads reached the 1024-file limit.", 409);
            var entry = new ManagedDownloadEntry(Guid.NewGuid(), sessionId, sessionId + ".wav", "audio/wav", new FileInfo(audio.Path).Length, trackId);
            var path = Path.Combine(directory, entry.Id.ToString("N") + ".json");
            WriteMetadata(path, entry);
            return Receipt(entry);
        }
        finally { writer.Release(); }
    }

    public async Task DeleteSessionAsync(Guid sessionId)
    {
        await writer.WaitAsync();
        try
        {
            SafePath(directory);
            if (!Directory.Exists(directory)) return;
            foreach (var metadata in Directory.EnumerateFiles(directory, "*.json"))
            {
                SafePath(metadata);
                if (new FileInfo(metadata).Length > 8192) continue;
                ManagedDownloadEntry? entry;
                try { entry = JsonSerializer.Deserialize<ManagedDownloadEntry>(File.ReadAllText(metadata), ApiJson.Options); }
                catch (JsonException) { continue; }
                if (entry?.SessionId != sessionId || Path.GetFileNameWithoutExtension(metadata) != entry.Id.ToString("N")) continue;
                var path = Path.ChangeExtension(metadata, ".bin");
                SafePath(path); File.Delete(path); File.Delete(metadata);
            }
        }
        finally { writer.Release(); }
    }

    private DownloadReceipt Receipt(ManagedDownloadEntry entry)
        => new(entry.Id, entry.FileName, entry.ContentType, entry.Length, options.Url + "/transfers/v1/downloads/" + entry.Id);

    private static void WriteMetadata(string path, ManagedDownloadEntry entry)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var output = new FileStream(temporary, options)) JsonSerializer.Serialize(output, entry, ApiJson.Options);
            File.Move(temporary, path);
        }
        finally { File.Delete(temporary); }
    }

    private static void SafePath(string path)
    {
        for (FileSystemInfo? entry = File.Exists(path) ? new FileInfo(path) : new DirectoryInfo(path); entry is not null; entry = Directory.GetParent(entry.FullName))
            if (entry.LinkTarget is not null || entry.Exists && entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new ServerException("unsafe_download_path", "Download paths must not contain symbolic links.", 400);
    }
}

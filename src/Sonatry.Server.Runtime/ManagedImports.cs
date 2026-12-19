using Sonatry.Api;
using System.Security.Cryptography;

namespace Sonatry.Server;

public sealed class ManagedImports
{
    public const int MaximumBytes = 100 * 1024 * 1024;
    private readonly string directory;
    private readonly SemaphoreSlim writer = new(1, 1);
    public ManagedImports(ServerOptions options)
    {
        directory = Path.Combine(Path.GetDirectoryName(options.ConfigurationPath)!, "imports");
        RejectLinks(directory);
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
    public async Task<ImportReceipt> SaveAsync(Stream stream, string name, long? length, CancellationToken token)
    {
        if (length is > MaximumBytes) throw new ServerException("import_too_large", "WAV import exceeds 100 MiB.", 413);
        await writer.WaitAsync(token);
        var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            RejectLinks(directory);
            var files = new DirectoryInfo(directory).GetFiles("*.wav");
            var remaining = 1024L * 1024 * 1024 - files.Sum(file => file.Length);
            if (files.Length >= 1024 || remaining <= 0 || length > remaining) throw QuotaExceeded();
            long bytes = 0;
            var signature = new byte[12]; var signatureBytes = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                BufferSize = 65536,
                Options = FileOptions.Asynchronous
            };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var output = new FileStream(temporary, options))
            {
                var buffer = new byte[65536]; int read;
                while ((read = await stream.ReadAsync(buffer, token)) > 0)
                {
                    bytes += read;
                    if (bytes > MaximumBytes) throw new ServerException("import_too_large", "WAV import exceeds 100 MiB.", 413);
                    if (bytes > remaining) throw QuotaExceeded();
                    hash.AppendData(buffer, 0, read);
                    var copied = Math.Min(signature.Length - signatureBytes, read);
                    buffer.AsSpan(0, copied).CopyTo(signature.AsSpan(signatureBytes)); signatureBytes += copied;
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                }
            }
            if (bytes < 44 || !signature.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !signature.AsSpan(8, 4).SequenceEqual("WAVE"u8))
                throw new ServerException("invalid_audio", "Upload a RIFF/WAVE file of at least 44 bytes.", 400);
            var id = new Guid(hash.GetHashAndReset().AsSpan(0, 16));
            var destination = ResolvePath(id); RejectLinks(destination);
            if (!File.Exists(destination)) File.Move(temporary, destination);
            var safeName = Path.GetFileName(name);
            return new(id, safeName.Length > 256 ? safeName[..256] : safeName, bytes);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            finally { writer.Release(); }
        }
    }
    public string Resolve(Guid id)
    {
        var path = ResolvePath(id); RejectLinks(path);
        if (!File.Exists(path)) throw new SonatryException("not_found", "Managed import not found. Upload a WAV first.");
        return path;
    }
    public CollectionPage<ImportReceipt> List(int offset = 0, int limit = 50)
    {
        if (offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Import offset must be nonnegative; limit 1–100.");
        RejectLinks(directory);
        var files = new DirectoryInfo(directory).GetFiles("*.wav").OrderByDescending(f => f.LastWriteTimeUtc).Skip(offset).Take(limit + 1).ToArray();
        var entries = files.Take(limit).Select(file =>
        {
            RejectLinks(file.FullName);
            return new ImportReceipt(Guid.ParseExact(Path.GetFileNameWithoutExtension(file.Name), "N"), file.Name, file.Length);
        }).ToArray();
        return new(entries, offset, limit, files.Length > limit ? offset + limit : null);
    }
    private string ResolvePath(Guid id) => Path.Combine(directory, id.ToString("N") + ".wav");
    private static ServerException QuotaExceeded()
        => new("import_quota", "Managed imports reached the 1 GiB/1024-file limit.", 409);
    private static void RejectLinks(string path)
    {
        for (FileSystemInfo? entry = File.Exists(path) ? new FileInfo(path) : new DirectoryInfo(path); entry is not null; entry = Directory.GetParent(entry.FullName))
            if (entry.LinkTarget is not null || entry.Exists && entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new ServerException("unsafe_import_path", "Managed import paths must not contain symbolic links.", 400);
    }
}

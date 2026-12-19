using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sonatry.Configuration;

namespace Sonatry.Server;

public sealed class AccessTokenStore
{
    private readonly StoredAccessToken[] tokens;
    private readonly ICredentialStore credentials;
    public AccessTokenStore(ServerOptions options)
    {
        credentials = CredentialService.ForConfiguration(options.ConfigurationPath).Store;
        if (!File.Exists(options.AccessFile))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(options.AccessFile)!);
            var defaults = new[] { new StoredAccessToken("owner", "sonatry-host-owner", ["read", "control", "configure"]), new("mcp-read", "sonatry-host-read", ["read"]) };
            foreach (var definition in defaults)
                if (credentials.Get(definition.CredentialName) is null) credentials.Set(definition.CredentialName, NewToken());
            var fileOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(options.AccessFile, fileOptions))
                JsonSerializer.Serialize(stream, defaults);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(options.AccessFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        if (new FileInfo(options.AccessFile).Length > 65536) throw new ArgumentException("Access file exceeds 64 KiB.");
        tokens = JsonSerializer.Deserialize<StoredAccessToken[]>(File.ReadAllText(options.AccessFile)) ?? throw new ArgumentException("Access file is empty.");
        if (tokens.Length is < 1 or > 32 ||
            tokens.Any(t => t is null || string.IsNullOrWhiteSpace(t.Name) || string.IsNullOrWhiteSpace(t.CredentialName) ||
                t.Permissions is null || t.Permissions.Any(p => p is not ("read" or "control" or "configure"))) ||
            tokens.DistinctBy(t => t.Name, StringComparer.Ordinal).Count() != tokens.Length ||
            tokens.DistinctBy(t => t.CredentialName, StringComparer.Ordinal).Count() != tokens.Length)
            throw new ArgumentException("Invalid access token definitions.");
    }
    public AccessIdentity? Authenticate(string? authorization)
    {
        if (authorization is null || !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || authorization.Length > 1024) return null;
        var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(authorization[7..]));
        return AuthenticateDigest(supplied);
    }
    public AccessIdentity? AuthenticateDigest(ReadOnlySpan<byte> supplied)
    {
        if (supplied.Length != SHA256.HashSizeInBytes) return null;
        AccessIdentity? match = null;
        foreach (var token in tokens)
        {
            if (credentials.Get(token.CredentialName) is not { Length: >= 32 } secret ||
                !CryptographicOperations.FixedTimeEquals(supplied, SHA256.HashData(Encoding.UTF8.GetBytes(secret)))) continue;
            // A reused key must never inherit permissions from the first entry in the file.
            if (match is not null) return null;
            match = new(token.Name, token.Permissions);
        }
        return match;
    }
    private static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}

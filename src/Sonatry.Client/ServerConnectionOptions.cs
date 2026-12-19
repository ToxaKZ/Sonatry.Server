using Sonatry.Configuration;

namespace Sonatry.Client;

public sealed record ServerConnectionOptions(
    Uri Server,
    string? ConfigurationPath = null,
    string? TokenCredential = null,
    string? TokenEnvironmentVariable = null,
    string? TokenFile = null)
{
    public SonatryClient CreateClient() => CreateClient(null);
    public SonatryClient CreateClient(string? clientInterface)
        => new(Server, ResolveToken()) { ClientInterface = clientInterface };

    public string ResolveToken()
    {
        ValidateServer(Server);
        var token = TokenCredential is not null
            ? CredentialService.ForConfiguration(ConfigurationPath ?? throw MissingConfiguration()).Store.Get(TokenCredential)
            : TokenFile is not null
                ? File.ReadAllText(TokenFile).Trim()
                : Environment.GetEnvironmentVariable(TokenEnvironmentVariable ?? "SONATRY_TOKEN");
        if (string.IsNullOrWhiteSpace(token))
            throw new SonatryException("server_token_missing", "Sonatry host credential is missing. Select --token-credential NAME with --config PATH, or --token-env NAME.");
        return token;
    }

    public static (ServerConnectionOptions Connection, string[] Arguments) Parse(string[] args, string defaultCredential = "sonatry-host-owner")
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var remaining = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (key is not ("--server" or "--config" or "--token-credential" or "--token-env" or "--token-file"))
            { remaining.Add(key); continue; }
            if (i + 1 >= args.Length || !values.TryAdd(key, args[++i]))
                throw new ArgumentException("Duplicate or incomplete connection option: " + key);
        }
        if (!values.TryGetValue("--server", out var address) || !Uri.TryCreate(address, UriKind.Absolute, out var server))
            throw new ArgumentException("--server URL is required for a connected command.");
        ValidateServer(server);
        if (new[] { "--token-credential", "--token-env", "--token-file" }.Count(values.ContainsKey) > 1)
            throw new ArgumentException("Choose one host token source: credential, environment variable or file.");
        var config = values.TryGetValue("--config", out var path) ? Path.GetFullPath(path) : null;
        var credential = values.GetValueOrDefault("--token-credential");
        var environment = values.GetValueOrDefault("--token-env");
        var file = values.TryGetValue("--token-file", out var filePath) ? Path.GetFullPath(filePath) : null;
        if (credential is not null && config is null) throw MissingConfiguration();
        if (credential is null && environment is null && file is null)
        {
            if (config is not null) credential = defaultCredential;
            else environment = "SONATRY_TOKEN";
        }
        return (new(server, config, credential, environment, file), remaining.ToArray());
    }

    private static void ValidateServer(Uri server)
    {
        if (!server.IsAbsoluteUri || server.Scheme is not ("http" or "https") || !server.IsLoopback && server.Scheme != "https" ||
            server.UserInfo.Length > 0 || server.Query.Length > 0 || server.Fragment.Length > 0)
            throw new ArgumentException("Use a loopback HTTP Sonatry URL or a trusted HTTPS URL without embedded credentials.");
    }

    private static ArgumentException MissingConfiguration()
        => new("--config PATH is required when selecting a stored host credential.");
}

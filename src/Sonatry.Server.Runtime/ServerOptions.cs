namespace Sonatry.Server;

public sealed record ServerOptions(string ConfigurationPath, string Url, string AccessFile, bool McpControl)
{
    public static ServerOptions Parse(string[] arguments)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var control = false;
        for (var i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] == "--mcp-control") { control = true; continue; }
            if (arguments[i] is not ("--config" or "--urls" or "--access-file") || i + 1 == arguments.Length || !values.TryAdd(arguments[i], arguments[++i]))
                throw new ArgumentException("Server: --config PATH [--urls http://127.0.0.1:18760 --access-file PATH --mcp-control]");
        }
        if (!values.TryGetValue("--config", out var path)) throw new ArgumentException("--config is required.");
        path = Path.GetFullPath(path);
        var url = values.GetValueOrDefault("--urls", "http://127.0.0.1:18760");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || !address.IsLoopback || address.Scheme is not ("http" or "https") ||
            address.AbsolutePath != "/" || address.Query.Length > 0 || address.UserInfo.Length > 0 || address.Fragment.Length > 0)
            throw new ArgumentException("This local host accepts a single loopback HTTP/HTTPS URL.");
        return new(path, address.GetLeftPart(UriPartial.Authority), Path.GetFullPath(values.GetValueOrDefault("--access-file", Path.Combine(Path.GetDirectoryName(path)!, "server-access.json"))), control);
    }
}

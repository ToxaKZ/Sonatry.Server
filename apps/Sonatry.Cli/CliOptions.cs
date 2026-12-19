namespace Sonatry.Cli;

internal static class CliOptions
{
    public static Dictionary<string, string> Read(string[] args, int start, string[] allowed, string[]? flags = null)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = start; i < args.Length; i++)
        {
            var key = args[i];
            if (flags?.Contains(key) == true)
            {
                if (!options.TryAdd(key, "true")) throw new ArgumentException("Duplicate option: " + key);
            }
            else if (!allowed.Contains(key) || i + 1 == args.Length || !options.TryAdd(key, args[++i]))
                throw new ArgumentException("Unknown, duplicate or incomplete option: " + key);
        }
        return options;
    }
    public static int Number(this Dictionary<string, string> options, string key, int fallback)
        => options.TryGetValue(key, out var value) ? int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : fallback;
}

using System.Text;

namespace Sonatry.LegacyImport;

public sealed record ImportOptions(string SourceCopy, string Destination, string NotesScope = "local",
    string? AudioRoot = null, string? NativeData = null)
{
    public static ImportOptions Parse(string[] args)
    {
        if (args.Length < 1 || args[0] != "import" || (args.Length - 1) % 2 != 0)
            throw new ImportException("invalid_arguments", "Use import --source-copy PATH --destination NEW_DIRECTORY [--audio-root COPIED_AUDIO_DIRECTORY] [--notes-scope SCOPE] [--native-data LIBRARY].");
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var allowed = new HashSet<string>(["--source-copy", "--destination", "--audio-root", "--notes-scope", "--native-data"], StringComparer.Ordinal);
        for (var index = 1; index < args.Length; index += 2)
            if (!allowed.Contains(args[index]) || !values.TryAdd(args[index], args[index + 1]) || string.IsNullOrWhiteSpace(args[index + 1]))
                throw new ImportException("invalid_arguments", "Unknown, repeated or empty import argument.");
        if (!values.TryGetValue("--source-copy", out var source) || !values.TryGetValue("--destination", out var destination))
            throw new ImportException("invalid_arguments", "Both --source-copy and --destination are required.");
        var scope = values.GetValueOrDefault("--notes-scope", "local");
        if (string.IsNullOrWhiteSpace(scope) || Encoding.UTF8.GetByteCount(scope) > 128 || scope.Any(char.IsControl))
            throw new ImportException("invalid_scope", "The notes scope must contain 1–128 UTF-8 bytes without control characters.");
        return new(Path.GetFullPath(source), Path.GetFullPath(destination), scope,
            values.TryGetValue("--audio-root", out var audio) ? Path.GetFullPath(audio) : null,
            values.TryGetValue("--native-data", out var native) ? Path.GetFullPath(native) : null);
    }
}

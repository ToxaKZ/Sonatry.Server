namespace Sonatry.LegacyImport;

public sealed class ImportException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

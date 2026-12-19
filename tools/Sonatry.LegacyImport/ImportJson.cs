using System.Text.Json;

namespace Sonatry.LegacyImport;

internal static class ImportJson
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    internal static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new ImportException("invalid_legacy_json", "A stored legacy payload is empty.");
}

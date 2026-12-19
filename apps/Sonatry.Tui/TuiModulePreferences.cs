using System.Text.Json;

namespace Sonatry.Tui;

internal sealed class TuiModulePreferences(string path)
{
    public Dictionary<string, bool> Load()
    {
        if (!File.Exists(path)) return new(StringComparer.Ordinal);
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(path))
                ?? throw new JsonException();
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"Не удалось прочитать настройки интерфейса: {path}", error);
        }
    }

    public void Save(string moduleId, bool enabled)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var gate = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var values = Load();
        values[moduleId] = enabled;
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(values));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

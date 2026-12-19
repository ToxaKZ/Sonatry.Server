using System.Text.Json;
using Microsoft.Data.Sqlite;
using Sonatry.Data.Net;

namespace Sonatry.LegacyImport;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args is ["--help"] or ["help"])
        {
            Console.WriteLine("import --source-copy PATH --destination NEW_DIRECTORY [--audio-root COPIED_AUDIO_DIRECTORY] [--notes-scope SCOPE] [--native-data LIBRARY]");
            return 0;
        }
        try
        {
            var report = ArchiveImporter.Import(ImportOptions.Parse(args));
            Console.WriteLine(JsonSerializer.Serialize(new { ok = true, data = report }, ImportJson.Options));
            return 0;
        }
        catch (ImportException error) { return Failure(error.Code, error.Message); }
        catch (DataException error) { return Failure(error.Code, error.Message); }
        catch (SqliteException) { return Failure("legacy_read_failed", "The copied legacy SQLite archive could not be read."); }
        catch (JsonException) { return Failure("invalid_legacy_json", "A stored legacy payload does not match its schema."); }
        catch (IOException) { return Failure("import_io_failed", "Import file access failed; the destination was not published."); }
        catch (UnauthorizedAccessException) { return Failure("import_access_denied", "Import file access was denied; the destination was not published."); }
        catch (ArgumentException) { return Failure("invalid_arguments", "An import path or argument is invalid."); }
        catch (Exception) { return Failure("import_failed", "Import failed; no destination was published."); }
    }

    private static int Failure(string code, string message)
    {
        Console.Error.WriteLine(JsonSerializer.Serialize(new { ok = false, error = new { code, message } }, ImportJson.Options));
        return 1;
    }
}

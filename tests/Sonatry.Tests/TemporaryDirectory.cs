using Microsoft.Data.Sqlite;







namespace Sonatry.Tests;

internal sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sonatry-" + Guid.NewGuid());
    public string Database => System.IO.Path.Combine(Path, "meetings.db");
    public TemporaryDirectory() => Directory.CreateDirectory(Path);
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(Path, true); }
}

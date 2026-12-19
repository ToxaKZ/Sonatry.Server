using Sonatry.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class CommandLedgerTests
{
    [Fact]
    public void CompletedCommandsAreEvictedWithoutAHostLifetimeLimit()
    {
        using var directory = new TemporaryDirectory();
        var options = Options(directory.Path);
        var path = Path.Combine(directory.Path, "server-commands.json");
        var history = Enumerable.Range(0, CommandLedger.MaximumCommands).ToDictionary(index => $"old:{index:0000}",
            _ => new IdempotentCommand("old", "completed", Guid.NewGuid()));
        ServerStateFile.Write(path, history);
        var ledger = new CommandLedger(options);
        var expected = Guid.NewGuid();
        Assert.Equal(expected, ledger.Execute("session", "new", new { input = 1 }, () => expected));
        Assert.Equal(expected, ledger.Execute("session", "new", new { input = 1 }, () => throw new InvalidOperationException("duplicate")));
        var saved = ServerStateFile.Read<Dictionary<string, IdempotentCommand>>(path)!;
        Assert.Equal(CommandLedger.MaximumCommands, saved.Count);
        Assert.False(saved.ContainsKey("old:0000"));
        Assert.Equal(expected, saved["session:new"].ResourceId);
    }

    [Fact]
    public void RetentionExpiresCompletedCommandsButPreservesUnknownOutcomes()
    {
        using var directory = new TemporaryDirectory();
        var clock = new ManualTimeProvider();
        var ledger = new CommandLedger(Options(directory.Path), clock);
        var original = ledger.Execute("session", "finished", new { input = 1 }, Guid.NewGuid);
        Assert.Throws<IOException>(() => ledger.Execute("session", "unknown", new { input = 1 }, () => throw new IOException("uncertain")));
        clock.Advance(CommandLedger.CompletedRetention + TimeSpan.FromDays(1));
        var replacement = ledger.Execute("session", "finished", new { input = 2 }, Guid.NewGuid);
        Assert.NotEqual(original, replacement);
        var unknown = Assert.Throws<ServerException>(() => ledger.Execute("session", "unknown", new { input = 1 }, Guid.NewGuid));
        Assert.Equal("command_outcome_unknown", unknown.Code);
    }

    [Fact]
    public void ValidationFailureDoesNotReserveAnUnknownCommand()
    {
        using var directory = new TemporaryDirectory();
        var ledger = new CommandLedger(Options(directory.Path));
        var executed = false;
        Assert.Throws<ArgumentException>(() => ledger.Execute("session", "request", new { input = 1 }, () =>
        {
            executed = true;
            return Guid.NewGuid();
        }, validate: () => throw new ArgumentException("invalid input")));
        Assert.False(executed);
        var expected = Guid.NewGuid();
        Assert.Equal(expected, ledger.Execute("session", "request", new { input = 1 }, () => expected));
    }

    [Fact]
    public void FailedReservationWriteCanBeRetriedWithoutAFalseUnknownOutcome()
    {
        using var directory = new TemporaryDirectory();
        var ledger = new CommandLedger(Options(directory.Path));
        var path = Path.Combine(directory.Path, "server-commands.json");
        Directory.CreateDirectory(path);
        Assert.ThrowsAny<IOException>(() => ledger.Execute("session", "request", new { input = 1 }, Guid.NewGuid));
        Directory.Delete(path);
        var expected = Guid.NewGuid();
        Assert.Equal(expected, ledger.Execute("session", "request", new { input = 1 }, () => expected));
    }

    private static ServerOptions Options(string directory) => new(Path.Combine(directory, "config.json"),
        "http://127.0.0.1:18761", Path.Combine(directory, "access.json"), false);
}

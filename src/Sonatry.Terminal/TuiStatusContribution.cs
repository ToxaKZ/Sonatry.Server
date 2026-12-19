namespace Sonatry.Tui;

public sealed record TuiStatusContribution(string Id, Func<TuiHostContext, string?> Read,
    Func<TuiHostContext, bool>? IsAvailable = null, int Order = 0);

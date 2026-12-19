namespace Sonatry.Tui;

public sealed record TuiTabContribution(string Id, string Title, Func<TuiHostContext, TuiPage> Create,
    Func<TuiHostContext, bool>? IsAvailable = null, int Order = 0, bool IsDefault = false);

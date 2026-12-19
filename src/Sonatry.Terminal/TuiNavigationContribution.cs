namespace Sonatry.Tui;

public sealed record TuiNavigationContribution(string Id, string Title, Func<TuiHostContext, TuiPage> Create, int Order = 0,
    Func<TuiHostContext, bool>? IsAvailable = null);

namespace Sonatry.Tui;

public sealed record TuiInspectorContribution(string Id, string Title, Func<TuiHostContext, TuiPage> Create,
    Func<TuiHostContext, bool>? IsAvailable = null, int Order = 0, int Height = 6);

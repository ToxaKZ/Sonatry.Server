namespace Sonatry.Tui;

public sealed record TuiActionContribution(string Id, string Title, Func<TuiHostContext, Task> Execute, string? Screen = null,
    Func<TuiHostContext, bool>? CanExecute = null, string? Shortcut = null, bool ShowInHeader = false,
    IReadOnlyList<string>? RequiredPermissions = null, bool RequiresConfirmation = false,
    Func<TuiHostContext, string>? Label = null);

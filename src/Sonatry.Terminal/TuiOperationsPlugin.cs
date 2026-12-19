namespace Sonatry.Tui;

public sealed class TuiOperationsPlugin : ITuiPlugin
{
    public string Id => "operations";
    public string Title => "Общий каталог операций";
    public bool IsAvailable(TuiHostContext context) => context.Backend.GetCapability<IOperationBackend>() is not null;
    public IReadOnlyList<TuiNavigationContribution> Navigation { get; } = [
        new("operations", "Все операции", context => new TuiOperationsPage(context), 40)
    ];
}

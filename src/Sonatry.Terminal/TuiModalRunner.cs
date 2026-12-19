using Terminal.Gui.App;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiModalRunner : IDisposable
{
    private readonly IApplication app;
    private readonly Queue<Action> pending = new();
    public TuiModalRunner(IApplication app)
    {
        this.app = app;
        app.Iteration += OnIteration;
    }
    public Task<object?> RunAsync(IRunnable dialog)
    {
        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // 2.5.0 runs SynchronizationContext callbacks under its timer lock. Nested async dialogs must start outside it.
        pending.Enqueue(() =>
        {
            try { completion.TrySetResult(app.Run(dialog)); }
            catch (Exception error) { completion.TrySetException(error); }
        });
        return completion.Task;
    }
    private void OnIteration(object? sender, EventArgs<IApplication?> args)
    {
        if (pending.TryDequeue(out var action)) action();
    }
    public void Dispose() => app.Iteration -= OnIteration;
}

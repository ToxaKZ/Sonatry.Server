namespace Sonatry.Tests;

internal sealed class ShutdownProbe : IDisposable
{
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool Active { get; set; }
    public bool Disposed { get; private set; }
    public bool DisposedWhileActive { get; private set; }
    public void Dispose()
    {
        if (Disposed) return;
        DisposedWhileActive = Active;
        Disposed = true;
    }
}

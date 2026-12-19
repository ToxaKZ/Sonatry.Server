namespace Sonatry.Tui;

public static class TuiNotesBackendExtensions
{
    public static INotesBackend RequireNotes(this ITuiBackend backend)
        => backend.GetCapability<INotesBackend>()
            ?? throw new SonatryException("feature_unavailable", "Возможности Sonatry Notes не подключены к этому интерфейсу.");
}

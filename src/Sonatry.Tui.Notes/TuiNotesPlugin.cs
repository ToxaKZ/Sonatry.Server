namespace Sonatry.Tui;

public sealed class TuiNotesPlugin : ITuiPlugin
{
    public string Id => "notes";
    public string Title => "Текст и рабочее пространство";
    public bool CanDisable => false;
    public IReadOnlyList<TuiTabContribution> Tabs { get; } = [new("transcript", "Текст", context => new TuiTranscriptPage(context), Order: 0, IsDefault: true)];
    public IReadOnlyList<TuiNavigationContribution> Navigation { get; } = [
        new("history", "История", context => new TuiArchivePage(context), 10),
        new("settings", "Настройки", context => new TuiSettingsPage(context), 20, context => context.MayUse("configure"))];
    public IReadOnlyList<TuiInspectorContribution> InspectorSections { get; } = [new("session-profile", "Профиль", context => new TuiNotesTextPage(context,
        () => Task.FromResult(ProfileText(context))), context => context.Session is not null && context.SelectedSegment is null, Order: 0, Height: 10)];
    public IReadOnlyList<TuiActionContribution> Actions { get; } = [
        new("record", "Начать запись", TuiNotesActions.RecordAsync, CanExecute: context => context.Capabilities is not null && context.Session?.State != SessionState.Stopping,
            ShowInHeader: true, RequiredPermissions: ["control"], Label: TuiNotesActions.RecordingLabel),
        new("import", "Открыть аудиофайл", TuiNotesActions.ImportAsync, Shortcut: "Ctrl+O", RequiredPermissions: ["control"]),
        new("history", "Открыть историю", context => { context.Navigate("history"); return Task.CompletedTask; }),
        new("settings", "Настроить плагины и профили", context => { context.Navigate("settings"); return Task.CompletedTask; },
            ShowInHeader: true, RequiredPermissions: ["configure"], Label: _ => "Настройки"),
        new("meeting-details", "Заметки, итог и экспорт", async context => { if (context.SessionId is { } id) await new TuiMeetingDialog(context, id).ShowAsync(); },
            CanExecute: context => context.Session is not null),
        new("cancel", "Прервать запись", TuiNotesActions.CancelAsync, CanExecute: TuiNotesActions.Active, RequiredPermissions: ["control"])];

    private static string ProfileText(TuiHostContext context)
    {
        if (context.Session is not { } session) return "Выберите встречу.";
        var profile = session.Profile;
        var recognizer = context.Capabilities?.Modules.FirstOrDefault(module => module.Kind == ModuleKind.SpeechRecognizer && module.Id == profile.RecognizerId);
        var location = recognizer is null ? "" : recognizer.IsLocal ? " · локально" : " · внешний провайдер";
        return $"{profile.Id}\nASR: {profile.RecognizerId}{location}\nСегментация: {profile.SegmenterId}\nФрагменты до {profile.ChunkSeconds} с\nИсточники: {string.Join(", ", session.Tracks.Select(track => context.DescribeTrack(track.Id)))}";
    }
}

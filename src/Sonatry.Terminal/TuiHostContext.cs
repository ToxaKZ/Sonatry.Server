using Terminal.Gui.App;
using Terminal.Gui.Views;
using Sonatry.Api;

namespace Sonatry.Tui;

public sealed class TuiHostContext(ITuiBackend backend, TuiPluginRegistry registry, HostCapabilities? capabilities = null)
{
    internal TuiShell? Host { get; set; }
    public ITuiBackend Backend { get; } = backend;
    public TuiPluginRegistry Registry { get; } = registry;
    public HostCapabilities? Capabilities { get; internal set; } = capabilities;
    public IReadOnlyList<SessionSnapshot> Sessions { get; internal set; } = [];
    public SessionSnapshot? Session { get; internal set; }
    public Guid? SessionId => Session?.Id;
    public IReadOnlyList<TranscriptSegment> Segments { get; internal set; } = [];
    public int SegmentOffset { get; internal set; }
    public TranscriptSegment? SelectedSegment { get; internal set; }
    public string? ActiveTabId { get; internal set; }
    public bool FollowTail { get; set; } = true;
    // Unknown rights on an older server are a display hint; the server still authorizes every command.
    public IReadOnlySet<string>? Permissions { get; internal set; } = capabilities?.Permissions?.ToHashSet(StringComparer.Ordinal);
    public Func<TrackInput, string>? TrackLabel { get; set; }
    public string DescribeTrack(string id)
    {
        var track = Session?.Tracks.FirstOrDefault(item => item.Id == id);
        return track is not null ? TrackLabel?.Invoke(track) ?? track.Id : id;
    }
    public bool MayUse(string permission) => Permissions?.Contains(permission) != false;
    public void SelectSession(Guid id) => Host?.SelectSession(id);
    public void ForgetSession(Guid id) => Host?.ForgetSession(id);
    public void SelectSegment(Guid? id) => Host?.SelectSegment(id);
    public void SelectRelativeSegment(int direction) => Host?.SelectRelativeSegment(direction);
    public void NavigateTranscript(int offset) => Host?.NavigateTranscript(offset);
    public void SelectTab(string id) => Host?.SelectTab(id);
    public void SetModuleEnabled(string id, bool enabled) => Host?.SetModuleEnabled(id, enabled);
    public void ShowModules() => Host?.ShowModules();
    public void ShowCommands() => Host?.ShowCommands();
    public IApplication App => Host?.App ?? throw new InvalidOperationException("The TUI is not running.");
    public void Navigate(string id) => Host?.Navigate(id);
    public void ReturnToWorkspace() => Host?.ReturnToWorkspace();
    public void Show(TuiPage page) => Host?.ShowPage(page);
    public void Refresh(bool quiet = false) => Host?.Refresh(quiet);
    public void SetStatus(string text) => Host?.SetStatus(text);
    public void Perform(Func<Task> action, string activity = "Загрузка…") => Host?.Perform(action, activity);
    public Task<object?> RunDialogAsync(IRunnable dialog) => Host?.RunDialogAsync(dialog) ?? throw new InvalidOperationException("The TUI is not running.");
}

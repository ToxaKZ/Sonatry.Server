using Sonatry.Api;
using Sonatry.Configuration;
using Sonatry.Presentation;

namespace Sonatry.Tui;

public interface ITuiBackend : IAsyncDisposable
{
    T? GetCapability<T>() where T : class => this as T;
    string ConnectionLabel { get; }
    bool IsEmbedded { get; }
    Task<HostCapabilities> CapabilitiesAsync();
    Task<IReadOnlyList<SessionSnapshot>> SessionsAsync();
    Task<TranscriptPage> TranscriptAsync(Guid id, int offset = 0, int limit = 50);
    Task<IReadOnlyList<SessionSnapshot>> ArchiveAsync(int offset = 0, int limit = 50);
    Task DeleteMeetingAsync(Guid id);
    Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int offset = 0, int limit = 50);
    Task<SessionSnapshot> StartFileAsync(string path, string profile, string title, bool keepAudio);
    Task StopAsync(Guid id);
    Task CancelAsync(Guid id);
    Task<IReadOnlyList<AudioCaptureStatus>> CaptureAsync();
    Task<AudioCapturePermission> PermissionAsync(string sourceId);
    Task<SessionSnapshot> StartCaptureAsync(string title, IReadOnlyList<AudioCaptureSelection> selections, string profile);
    Task<IReadOnlyList<PanelSnapshot>> PanelsAsync(PanelContext context);
    Task<IReadOnlyList<PanelSnapshot>> PanelsAsync(PanelContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return PanelsAsync(context);
    }
    Task InvokePanelAsync(string panelId, PanelContext context, PanelAction action, IReadOnlyDictionary<string, string> input);
    Task<ConfigurationSnapshot> ConfigurationAsync();
    Task MutateAsync(ConfigurationMutation mutation);
    Task ReloadAsync();
    Task<IReadOnlyList<string>> CredentialsAsync();
    Task SetCredentialAsync(string name, string value);
    Task RemoveCredentialAsync(string name);
    Task<IReadOnlyList<DerivedArtifact>> ArtifactsAsync(Guid id, string kind, int offset = 0, int limit = 50);
    Task<IReadOnlyList<JobSnapshot>> JobsAsync();
    Task<JobSnapshot> CancelJobAsync(Guid id);
    Task<IReadOnlyList<string>> AudioTracksAsync(Guid id);
    Task DownloadAudioAsync(Guid id, string trackId, string path);
    Task<RecognitionPreviewResult> PreviewAsync(string path, RecognitionPreviewOptions options, CancellationToken token = default)
        => throw new SonatryException("unsupported", "Сервер пока не поддерживает подбор распознавания.");
    Task SavePreviewAsync(RecognitionPreviewResult result, CancellationToken token = default)
        => throw new SonatryException("unsupported", "Сервер пока не поддерживает сохранение пробного варианта.");
}

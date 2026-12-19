using System.ComponentModel;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Server;
using Sonatry.Configuration;

namespace Sonatry.Server;

[McpServerToolType]
public sealed class McpPreviewTools(ServerOperations operations, IHttpContextAccessor http)
{
    private AccessIdentity Actor => RequestSecurity.Identity(http.HttpContext ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401));

    [McpServerTool(Name = "sonatry_preview_recording", ReadOnly = false, OpenWorld = true),
     Description("Run a recognition experiment on one excerpt from an existing managed WAV import using a draft configuration. Requires control and configure permissions. Does not save the draft or create an archived meeting. The selected plugin configuration governs any external processing. Only call when the user requests this experiment.")]
    public Task<string> PreviewRecording(Guid importId, RecognitionPreviewOptions options, CancellationToken cancellationToken = default)
        => McpResults.ReadAsync(async () => await operations.PreviewAsync(Actor, importId, options, cancellationToken));

    [McpServerTool(Name = "sonatry_save_preview", ReadOnly = false, OpenWorld = false),
     Description("Save the exact configuration snapshot from a completed recognition preview when the user chooses that result. Rejects edited results and stale base configuration revisions. Requires configure permission. Apply the saved settings separately with sonatry_config_reload.")]
    public string SavePreview(RecognitionPreviewResult result)
        => McpResults.Read(() => operations.SavePreview(Actor, result));
}

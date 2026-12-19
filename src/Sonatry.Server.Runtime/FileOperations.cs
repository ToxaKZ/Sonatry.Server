using Sonatry.Net.Host;
using System.Text;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Application;

namespace Sonatry.Server;

internal static class FileOperations
{
    public static void Register(ServerOperationBuilder b, ServerOperations o, ManagedImports imports, ManagedDownloads downloads)
    {
        b.Add<PageOperationInput, CollectionPage<ImportReceipt>>("imports.list", "Загруженные WAV", "files", ["control"], (i, _) => imports.List(i.Offset, i.Limit));
        b.Add<EmptyOperationInput, TransferEndpoint>("imports.upload", "Подготовить загрузку WAV", "files", ["control"], (_, _) =>
            new("POST", o.Workspace.Options.Url + "/transfers/v1/imports", "audio/wav", ManagedImports.MaximumBytes,
                "Upload a local WAV as the raw request body with bearer authentication. CLI: operations import FILE; TUI/Web: choose a file. The response supplies importId for sessions.start/preview.run. Never provide arbitrary server paths."));
        b.AddAsync<AudioOperationInput, DownloadReceipt>("audio.download", "Подготовить скачивание сохранённой дорожки", "files", ["read"],
            (i, a, t) => downloads.RegisterAudioAsync(a, i.SessionId, i.TrackId, t));
        b.Add<DownloadOperationInput, DownloadReceipt>("downloads.get", "Данные и ссылка скачивания", "files", ["read"], (i, a) => downloads.Get(a, i.DownloadId).Receipt);
        b.AddAsync<ExportOperationInput, DownloadReceipt>("archive.export", "Экспорт JSON, Markdown, SRT или WebVTT", "files", ["read"], async (i, a, t) =>
        {
            var session = o.Session(a, i.SessionId);
            var document = o.Workspace.Use(r => r.Sessions.GetTranscript(i.SessionId)) with { Session = session };
            if (document.Segments.Sum(s => (long)s.Text.Length) > 10_000_000) throw new ServerException("response_limit", "Export text exceeds the 10 million character limit.", 413);
            var format = i.Format.ToLowerInvariant();
            var text = format == "json" ? JsonSerializer.Serialize(document, ApiJson.Options) : TranscriptExport.Text(document, format);
            var extension = format is "markdown" or "md" ? "md" : format;
            var contentType = format switch { "json" => "application/json", "srt" => "application/x-subrip", "vtt" => "text/vtt", _ => "text/markdown" };
            using var content = new MemoryStream(Encoding.UTF8.GetBytes(text));
            return await downloads.SaveAsync(i.SessionId, i.SessionId + "." + extension, contentType, content, t);
        });
    }
}

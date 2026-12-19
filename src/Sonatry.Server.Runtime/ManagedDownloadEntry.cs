namespace Sonatry.Server;

internal sealed record ManagedDownloadEntry(Guid Id, Guid SessionId, string FileName, string ContentType, long Length, string? TrackId = null);

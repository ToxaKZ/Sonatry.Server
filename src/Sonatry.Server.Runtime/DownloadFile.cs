using Sonatry.Api;

namespace Sonatry.Server;

public sealed record DownloadFile(string Path, DownloadReceipt Receipt);

using System.Text.Json;
using Sonatry.Api;

namespace Sonatry.Tui;

public interface IOperationBackend
{
    Task<IReadOnlyList<OperationDefinition>> OperationsAsync(CancellationToken token = default);
    Task<JsonElement> InvokeOperationAsync(string id, OperationInvocation invocation, CancellationToken token = default);
    bool CanTransferFiles => false;
    Task<ImportReceipt> ImportWavAsync(string path, CancellationToken token = default)
        => throw new SonatryException("unsupported", "Импорт каталога доступен при подключении к серверу. Во встроенном режиме открывайте WAV обычной командой.");
    Task DownloadAsync(Guid id, string path, CancellationToken token = default)
        => throw new SonatryException("unsupported", "Загрузка артефактов каталога доступна при подключении к серверу.");
}

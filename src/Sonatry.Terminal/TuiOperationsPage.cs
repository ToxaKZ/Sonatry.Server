using System.Text.Json;
using Sonatry.Api;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiOperationsPage : TuiPage
{
    private readonly TextField search = new() { X = 8, Y = 1, Width = Dim.Percent(40) };
    private readonly TableView table = TuiWidgets.Table("Операция", "Раздел");
    private readonly TuiTextView output = TuiWidgets.Text("Выберите операцию слева, затем нажмите «Выполнить». Параметры берутся из описания операции.");
    private readonly Label description = new() { X = 1, Y = 0, Width = Dim.Fill(1), Height = 3 };
    private readonly Button invoke;
    private readonly Button download;
    private DownloadReceipt? receipt;
    private IReadOnlyList<OperationDefinition> operations = [];
    private OperationDefinition[] visible = [];
    private string? selected;

    public TuiOperationsPage(TuiHostContext context) : base(context)
    {
        Title = "Все операции";
        var searchLabel = new Label { X = 1, Y = 1, Text = "Поиск:" };
        TuiTheme.Apply(searchLabel, TuiTheme.Muted);
        var list = TuiWidgets.Frame("Операции", 5);
        list.Width = Dim.Percent(45);
        list.Add(table);
        var result = TuiWidgets.Frame("Описание и результат", 5);
        result.X = Pos.Right(list);
        result.Width = Dim.Fill();
        output.Y = 4;
        output.Height = Dim.Fill();
        result.Add(description, output);
        invoke = TuiWidgets.Button("Выполнить", () => Context.Perform(InvokeAsync, "Выполняем операцию…"), Pos.Right(search) + 1, 1, primary: true);
        var back = TuiWidgets.Button("К встрече", Context.ReturnToWorkspace, Pos.Right(invoke), 1);
        var upload = TuiWidgets.Button("Импорт WAV", () => Context.Perform(ImportAsync, "Загружаем WAV…"), 1, 3);
        download = TuiWidgets.Button("Сохранить файл", () => Context.Perform(DownloadAsync, "Сохраняем файл…"), Pos.Right(upload), 3);
        upload.Enabled = Backend.GetCapability<IOperationBackend>()?.CanTransferFiles == true;
        download.Enabled = false;
        Add(search, searchLabel, invoke, back, upload, download, list, result);
        search.TextChanged += (_, _) => Filter();
        table.ValueChanged += (_, _) => Select();
        table.Accepted += (_, _) => Context.Perform(InvokeAsync, "Выполняем операцию…");
    }

    public override async Task RefreshAsync()
    {
        var backend = Backend.GetCapability<IOperationBackend>();
        if (backend is null) return;
        operations = await backend.OperationsAsync();
        if (!Detached) Filter();
    }

    private void Filter()
    {
        var query = search.Text;
        visible = operations.Where(operation => string.Join(' ', operation.Id, operation.Title, operation.Category)
            .Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        TuiWidgets.SetRows(table, ["Операция", "Раздел"], visible.Select(operation => new[] { operation.Title, operation.Category }));
        Select();
    }

    private OperationDefinition? Selected => visible.ElementAtOrDefault(table.Value?.SelectedCell.Y ?? -1);

    private void Select()
    {
        var operation = Selected;
        invoke.Enabled = operation is not null && operation.Permissions.All(Context.MayUse);
        description.Text = operation is null ? "Подходящих операций нет." : TuiWidgets.Safe(operation.Id + " · v" + operation.Version + "\n" + operation.Description);
        if (selected == operation?.Id) return;
        selected = operation?.Id;
        receipt = null;
        download.Enabled = false;
        output.Text = "Параметры и подтверждение будут запрошены перед выполнением.";
    }

    private async Task InvokeAsync()
    {
        if (!invoke.Enabled || Selected is not { } operation || Backend.GetCapability<IOperationBackend>() is not { } backend) return;
        var fields = TuiOperationForm.Fields(operation, Context.SessionId, Context.SelectedSegment?.SegmentId);
        JsonElement input;
        while (true)
        {
            var values = fields.Count == 0 ? new Dictionary<string, string>() : TuiForms.Edit(App!, operation.Title, fields, "Выполнить");
            if (values is null || Detached) return;
            try { input = TuiOperationForm.ReadInput(operation, values); break; }
            catch (Exception error) when (error is JsonException or SonatryException)
            {
                TuiForms.Show(App!, "Параметры операции", error.Message);
                fields = fields.Select(field => field with { Value = values.GetValueOrDefault(field.Id, field.Value) }).ToArray();
            }
        }
        if (operation.RequiresConfirmation && !TuiForms.Confirm(App!, TuiWidgets.Safe(operation.Title), operation.Description + "\n\nПодтвердить выполнение?")) return;
        var result = await backend.InvokeOperationAsync(operation.Id, new(input, operation.RequiresConfirmation));
        if (Detached) return;
        output.Text = operation.SensitiveInput ? "Операция выполнена. Значения скрыты." : TuiWidgets.Safe(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        receipt = null;
        if (!operation.SensitiveInput && result.ValueKind == JsonValueKind.Object &&
            result.TryGetProperty("fileName", out _) && result.TryGetProperty("contentType", out _) &&
            result.TryGetProperty("length", out _) && result.TryGetProperty("url", out _))
            receipt = result.Deserialize<DownloadReceipt>(ApiJson.Options);
        download.Enabled = receipt is not null && backend.CanTransferFiles;
        Context.Refresh(quiet: true);
    }

    private async Task ImportAsync()
    {
        if (Backend.GetCapability<IOperationBackend>() is not { CanTransferFiles: true } backend) return;
        var path = TuiForms.File(App!, false, "Импорт WAV для операций");
        if (path is null || Detached) return;
        var imported = await backend.ImportWavAsync(path);
        if (Detached) return;
        receipt = null;
        download.Enabled = false;
        output.Text = "WAV загружен. Используйте importId для запуска распознавания или пробного прогона.\n\n" +
            TuiWidgets.Safe(JsonSerializer.Serialize(imported, new JsonSerializerOptions(ApiJson.Options) { WriteIndented = true }));
    }

    private async Task DownloadAsync()
    {
        if (receipt is not { } file || Backend.GetCapability<IOperationBackend>() is not { CanTransferFiles: true } backend) return;
        var path = TuiForms.File(App!, true, TuiWidgets.Safe("Сохранить " + file.FileName));
        if (path is null || Detached) return;
        await backend.DownloadAsync(file.Id, path);
        if (!Detached) Context.SetStatus("Файл сохранён: " + path);
    }
}

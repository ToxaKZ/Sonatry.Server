using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiCredentialsPage : TuiPage
{
    private readonly TableView table = TuiWidgets.Table("Имя credential", "Состояние");
    private IReadOnlyList<string> names = [];
    public TuiCredentialsPage(TuiHostContext shell) : base(shell)
    {
        var frame = TuiWidgets.Frame("Ключи подключений · значения скрыты", 2); frame.Height = Dim.Fill(2); frame.Add(table); Add(frame);
        var add = TuiWidgets.Button("Добавить ключ", () => Context.Perform(() => EditAsync(null)), primary: true);
        var replace = TuiWidgets.Button("Заменить", () => Context.Perform(() => EditAsync(Selected)), Pos.Right(add));
        var remove = TuiWidgets.Button("Удалить", () => Context.Perform(RemoveAsync), Pos.Right(replace));
        Add(add, replace, remove, new Label { X = 1, Y = Pos.AnchorEnd(2), Width = Dim.Fill(1), Text = "В настройках LLM-провайдера укажите имя credential. Ключи не входят в общую конфигурацию." });
        table.Accepted += (_, _) => Context.Perform(() => EditAsync(Selected));
    }
    private string? Selected => names.ElementAtOrDefault(table.Value?.SelectedCell.Y ?? -1);
    public override async Task RefreshAsync()
    {
        var current = await Backend.CredentialsAsync();
        if (Detached) return;
        names = current;
        TuiWidgets.SetRows(table, ["Имя credential", "Состояние"], names.Select(name => new[] { name, "Сохранён · значение скрыто" }));
    }
    private async Task EditAsync(string? name)
    {
        var values = TuiForms.Edit(App!, name is null ? "Добавить ключ" : "Заменить ключ", [new("name", "Имя credential", name ?? "openai"), new("secret", "Ключ · скрытый ввод", Secret: true)]);
        if (values is null) return;
        await Backend.SetCredentialAsync(values["name"], values["secret"]);
        values.Clear();
        await RefreshAsync();
    }
    private async Task RemoveAsync()
    {
        if (Selected is not { } name || !TuiForms.Confirm(App!, "Удалить ключ", "Удалить credential «" + name + "»?")) return;
        await Backend.RemoveCredentialAsync(name);
        await RefreshAsync();
    }
}

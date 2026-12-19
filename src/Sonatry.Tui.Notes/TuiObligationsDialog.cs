using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiObligationsDialog(TuiHostContext shell)
{
    public async Task ShowAsync()
    {
        var obligations = await shell.Backend.RequireNotes().ObligationsAsync();
        using var dialog = new Dialog { Title = "Обязательства", Width = Dim.Percent(95), Height = Dim.Percent(85), BorderStyle = LineStyle.Rounded };
        TuiTheme.Apply(dialog);
        var table = TuiWidgets.Table("Статус", "Обязательство", "Исполнитель", "Срок"); table.Y = 2; table.Height = Dim.Fill(2);
        void Render() => TuiWidgets.SetRows(table, ["Статус", "Обязательство", "Исполнитель", "Срок"], obligations.Select(item => new[] { TuiTaskProposalsDialog.Status(item.Status), item.Text, item.Owner ?? "", item.Due ?? "" }));
        var edit = TuiWidgets.Button("Изменить", () => shell.Perform(async () =>
        {
            var selected = obligations.ElementAtOrDefault(table.Value?.SelectedCell.Y ?? -1);
            if (selected is null || selected.Status is "rejected" or "superseded") return;
            var values = TuiForms.Edit(shell.App!, "Обязательство", [new("text", "Текст", selected.Text), new("owner", "Исполнитель", selected.Owner ?? ""),
                new("due", "Срок", selected.Due ?? ""), new("status", "Статус", selected.Status, ["proposed", "confirmed", "completed", "canceled"])]);
            if (values is null) return;
            await shell.Backend.RequireNotes().EditObligationAsync(new(selected.Id, selected.Revision, values["text"], values["owner"], values["due"], values["status"]));
            obligations = await shell.Backend.RequireNotes().ObligationsAsync(); Render();
        }));
        var agenda = TuiWidgets.Button("Повестка", () => shell.Perform(async () =>
        {
            var content = await shell.Backend.RequireNotes().AgendaAsync();
            TuiForms.Show(shell.App!, "Повестка", System.Text.Json.JsonSerializer.Serialize(content, Configuration.ConfigurationStore.JsonOptions));
        }), Pos.Right(edit));
        dialog.Add(edit, agenda, table); Render();
        dialog.AddButton(TuiWidgets.PlainButton("Закрыть"));
        await shell.RunDialogAsync(dialog);
    }
}

using Sonatry.Presentation;

namespace Sonatry.Tui;

public static class TuiPanelDialog
{
    public static async Task ShowAsync(TuiHostContext shell, PanelContext context, string title = "Панели модулей",
        Func<PanelSnapshot, string>? present = null)
    {
        var panels = await shell.Backend.PanelsAsync(context);
        Show(panels);
        if (!shell.MayUse("control")) return;
        var actions = panels.SelectMany(panel => (panel.Content?.Actions ?? []).Select(action => (Panel: panel, Action: action))).ToArray();
        if (actions.Length == 0) return;
        var names = actions.Select(item => item.Panel.Definition.Title + " · " + item.Action.Label).ToArray();
        if (TuiForms.ChooseIndex(shell.App!, "Действия модулей", names) is not { } choice) return;
        var selected = actions[choice];
        var fields = selected.Action.Inputs?.Select(field => new TuiField(field.Id, field.Label, field.Default ?? "")).ToArray() ?? [];
        var input = fields.Length > 0 ? TuiForms.Edit(shell.App!, selected.Action.Label, fields, "Выполнить") : new Dictionary<string, string>();
        if (input is null || selected.Action.RequiresConfirmation && !TuiForms.Confirm(shell.App!, "Действие модуля", "Выполнить «" + selected.Action.Label + "»?")) return;
        await shell.Backend.InvokePanelAsync(selected.Panel.Definition.Id, context, selected.Action, input);
        if (present is not null) Show(await shell.Backend.PanelsAsync(context));

        void Show(IReadOnlyList<PanelSnapshot> snapshots)
        {
            var text = snapshots.Count == 0 ? "Для этого экрана нет подключённых модулей."
                : string.Join("\n\n", snapshots.Select(panel => present?.Invoke(panel) ?? string.Join("\n", TerminalPanelRenderer.Render(panel, 90))));
            TuiForms.Show(shell.App!, title, text);
        }
    }
}

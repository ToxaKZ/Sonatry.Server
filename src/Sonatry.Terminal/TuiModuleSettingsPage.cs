using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiModuleSettingsPage : TuiPage
{
    private readonly List<(string Id, CheckBox Input)> checks = [];
    private bool restoring;
    public override bool Live => true;

    public TuiModuleSettingsPage(TuiHostContext context) : base(context)
    {
        Title = "Модули интерфейса";
        var description = new Label
        {
            X = 1, Width = Dim.Fill(1), Height = 2,
            Text = "Вкладки, подписи к репликам и секции инспектора. Изменения видны сразу."
        };
        TuiTheme.Apply(description, TuiTheme.Muted);
        var body = new View { Y = 2, Width = Dim.Fill(), Height = Dim.Fill(), CanFocus = true };
        body.SetContentHeight(Context.Registry.Plugins.Count);
        body.ViewportSettings |= ViewportSettingsFlags.HasVerticalScrollBar;
        Add(description, body);

        var row = 0;
        foreach (var plugin in Context.Registry.Plugins)
        {
            var check = new CheckBox
            {
                X = 1, Y = row++, Text = TuiWidgets.Safe(plugin.Title),
                Enabled = plugin.CanDisable,
                Value = CurrentValue(plugin.Id)
            };
            checks.Add((plugin.Id, check));
            TuiForms.AddInput(body, check);
            check.ValueChanged += (_, _) =>
            {
                if (restoring || Detached || !check.Enabled) return;
                Context.Perform(async () =>
                {
                    try { Context.SetModuleEnabled(plugin.Id, check.Value == CheckState.Checked); }
                    finally { await RefreshAsync(); }
                }, "Сохраняем настройку…");
            };
        }
    }

    public override Task RefreshAsync()
    {
        if (Detached) return Task.CompletedTask;
        restoring = true;
        foreach (var (id, input) in checks)
        {
            var value = CurrentValue(id);
            if (input.Value != value) input.Value = value;
        }
        restoring = false;
        return Task.CompletedTask;
    }

    private CheckState CurrentValue(string id) => Context.Registry.IsEnabled(id) ? CheckState.Checked : CheckState.UnChecked;
}

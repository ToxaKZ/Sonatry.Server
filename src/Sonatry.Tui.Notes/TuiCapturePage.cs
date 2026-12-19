using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiCapturePage : TuiPage
{
    private readonly List<TuiCaptureSource> sources = [];
    private readonly TextField title = new() { X = 1, Y = 1, Width = Dim.Percent(65), Text = "Встреча " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
    private readonly DropDownList profile;
    private readonly View cards = new() { X = 0, Y = 3, Width = Dim.Fill(), Height = Dim.Fill(3), CanFocus = true };
    private readonly Button start;

    public TuiCapturePage(TuiHostContext shell) : base(shell)
    {
        Title = "Новая запись";
        var capabilities = shell.Capabilities ?? throw new InvalidOperationException("Сведения о host ещё не загружены.");
        profile = TuiForms.Dropdown(capabilities.Profiles.Keys.ToArray(), capabilities.Profiles.ContainsKey("capture") ? "capture" : capabilities.ActiveProfile);
        profile.X = Pos.Percent(69); profile.Y = 1; profile.Width = Dim.Fill(1);
        Add(new Label { X = 1, Text = "Название встречи" }, new Label { X = Pos.Percent(69), Text = "Профиль обработки" }, title, profile, cards);
        start = TuiWidgets.Button("Разрешить и начать", () => Context.Perform(StartAsync, "Запускаем выбранные источники…"), 1, primary: true);
        start.Y = Pos.AnchorEnd(2); start.Enabled = false;
        var refresh = TuiWidgets.Button("Обновить устройства", () => Context.Refresh(), Pos.Right(start) + 1);
        refresh.Y = Pos.Top(start);
        var back = TuiWidgets.Button("Назад", () => Context.SelectTab("transcript"), Pos.Right(refresh) + 1); back.Y = Pos.Top(start);
        Add(start, refresh, back);
    }
    public override async Task RefreshAsync()
    {
        var statuses = await Backend.CaptureAsync();
        if (Detached) return;
        foreach (var old in cards.SubViews.ToArray()) { cards.Remove(old); old.Dispose(); }
        sources.Clear();
        var row = 0;
        foreach (var status in statuses)
        {
            var frame = TuiWidgets.Frame(TuiNames.Track(status.SourceId), row); frame.Height = 7;
            var selected = new CheckBox { X = 1, Y = 0, Text = "Записывать этот источник", Enabled = status.Available && status.Devices.Count > 0 };
            var devices = TuiForms.Dropdown(status.Devices.Select(device => device.Name).ToArray(), status.Devices.FirstOrDefault(device => device.IsDefault)?.Name ?? status.Devices.FirstOrDefault()?.Name ?? "Нет устройств");
            devices.X = 1; devices.Y = 1; devices.Width = Dim.Fill(2); devices.Enabled = selected.Enabled;
            var state = new Label { X = 1, Y = 3, Width = Dim.Fill(20), Height = 2, Text = TuiWidgets.Safe(status.UnavailableReason ?? TuiNames.Permission(status.Permission)) };
            TuiTheme.Apply(state, TuiTheme.Muted);
            var info = TuiWidgets.Button("Разрешения", () => TuiForms.Show(App!, status.DisplayName, status.Permission.Message), Pos.AnchorEnd(19), 3);
            frame.Add(selected, devices, state, info);
            cards.Add(frame);
            sources.Add(new(status, selected, devices));
            selected.ValueChanged += (_, _) => start.Enabled = sources.Any(source => source.Selected.Value == CheckState.Checked);
            row += 7;
        }
        if (statuses.Count == 0) cards.Add(new Label { X = 1, Y = 1, Width = Dim.Fill(), Height = 3,
            Text = "Нет включённых источников записи. Добавьте source-плагин в разделе «Модули» и примените конфигурацию." });
        start.Enabled = false;
    }
    private async Task StartAsync()
    {
        var selected = sources.Where(source => source.Selected.Value == CheckState.Checked).ToArray();
        if (selected.Length == 0) throw new SonatryException("invalid_capture_selection", "Выберите хотя бы один источник.");
        start.Enabled = false;
        try
        {
            foreach (var source in selected.Where(source => source.Status.Permission.CanRequest))
            {
                var permission = await Backend.PermissionAsync(source.Status.SourceId);
                if (permission.State is "denied" or "restricted") throw new SonatryException("capture_permission_denied", permission.Message);
            }
            var session = await Backend.StartCaptureAsync(title.Text, selected.Select(source => source.Selection()).ToArray(), profile.Value!);
            if (!Detached)
            {
                Context.SelectSession(session.Id);
                Context.SelectTab("transcript");
            }
        }
        finally { if (!Detached) start.Enabled = true; }
    }
}

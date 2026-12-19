using Sonatry.Configuration;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiInterfacesPage : TuiPage
{
    private string[] ids = [];
    private static readonly string[] Columns = ["Интерфейс", "Сейчас", "При следующем запуске"];
    private readonly TableView table = TuiWidgets.Table(Columns);
    private readonly Label status = new() { Y = Pos.AnchorEnd(2), Width = Dim.Fill(), Height = 2 };
    private readonly Button toggle;
    private InterfaceSettings? saved;
    private bool changing;

    public TuiInterfacesPage(TuiHostContext context) : base(context)
    {
        var frame = TuiWidgets.Frame("Интерфейсы", 2);
        frame.Height = Dim.Fill(2);
        frame.Add(table);
        toggle = TuiWidgets.Button("Включить", () => Context.Perform(ToggleAsync), primary: true);
        toggle.Enabled = false;
        Add(toggle, frame, status);
        table.ValueChanged += (_, _) => UpdateToggle();
    }

    public override async Task RefreshAsync()
    {
        var snapshot = await Backend.ConfigurationAsync();
        if (Detached) return;
        var active = snapshot.ActiveInterfaces;
        if (active is null && !Backend.IsEmbedded)
        {
            saved = null;
            TuiWidgets.SetRows(table, Columns, []);
            status.Text = "Для настройки интерфейсов обновите сервер Sonatry.";
            UpdateToggle();
            return;
        }

        var next = snapshot.Configuration.Interfaces ?? active ?? new InterfaceSettings();
        saved = next;
        ids = next.Enabled.Keys.Concat(active?.Enabled.Keys ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        TuiWidgets.SetRows(table, Columns, ids.Select(id => new[]
        {
            id.ToUpperInvariant(), active is null ? "—" : State(active.IsEnabled(id)), State(next.IsEnabled(id))
        }));
        status.Text = Backend.IsEmbedded ? "Набор применяется при следующем запуске Sonatry."
            : active != next ? "Перезапустите сервер, чтобы применить сохранённый набор." : "";
        UpdateToggle();
    }

    private string? Selected()
    {
        var row = table.Value?.SelectedCell.Y ?? -1;
        return row >= 0 && row < ids.Length ? ids[row] : null;
    }

    private void UpdateToggle()
    {
        var id = Selected();
        toggle.Enabled = !changing && saved is not null && id is not null && Context.MayUse("configure");
        TuiWidgets.SetButtonText(toggle, id is not null && saved?.IsEnabled(id) == true ? "Выключить" : "Включить");
    }

    private async Task ToggleAsync()
    {
        if (!toggle.Enabled || saved is null || Selected() is not { } id) return;
        var enabled = !saved.IsEnabled(id);
        changing = true;
        UpdateToggle();
        try
        {
            await Backend.MutateAsync(new("enableInterface", Key: id, Enabled: enabled));
            if (!Detached) await RefreshAsync();
        }
        finally
        {
            changing = false;
            if (!Detached) UpdateToggle();
        }
    }

    private static string State(bool enabled) => enabled ? "Включён" : "Выключен";
}

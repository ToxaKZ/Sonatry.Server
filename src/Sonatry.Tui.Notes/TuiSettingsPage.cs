using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiSettingsPage : TuiPage
{
    private readonly DropDownList sections;
    private readonly View content = new() { X = 0, Y = 3, Width = Dim.Fill(), Height = Dim.Fill(), CanFocus = true };
    private TuiPage? selected;
    public override bool Live => selected?.Live == true;
    public TuiSettingsPage(TuiHostContext context) : base(context)
    {
        Title = "Настройки";
        sections = TuiForms.Dropdown(["Модули обработки", "Профили", "Модули интерфейса", "Интерфейсы", "Ключи", "Общие", "Задания анализа"], "Модули обработки");
        sections.X = 1; sections.Y = 1; sections.Width = Dim.Percent(55);
        var back = TuiWidgets.Button("К встрече", Context.ReturnToWorkspace, Pos.AnchorEnd(14), 1);
        Add(sections, back, content);
        sections.ValueChanged += (_, _) => Select(); Select();
    }
    private void Select()
    {
        if (selected is not null) { content.Remove(selected); selected.Detach(); }
        selected = sections.Value switch
        {
            "Модули обработки" => new TuiConfigurationPage(Context, TuiConfigurationSection.Plugins),
            "Профили" => new TuiConfigurationPage(Context, TuiConfigurationSection.Profiles),
            "Модули интерфейса" => new TuiModuleSettingsPage(Context),
            "Интерфейсы" => new TuiInterfacesPage(Context),
            "Ключи" => new TuiCredentialsPage(Context),
            "Общие" => new TuiConfigurationPage(Context, TuiConfigurationSection.Host),
            _ => new TuiJobsPage(Context)
        };
        selected.Width = Dim.Fill(); selected.Height = Dim.Fill(); content.Add(selected); Context.Refresh();
    }
    public override async Task RefreshAsync()
    {
        var target = selected;
        if (target is not null) await target.RefreshAsync();
        if (!Detached && selected != target) await RefreshAsync();
    }
}

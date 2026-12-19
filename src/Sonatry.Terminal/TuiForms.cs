using System.Collections.ObjectModel;
using System.Globalization;
using Sonatry.Configuration;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public static class TuiForms
{
    public static Dictionary<string, string>? Edit(IApplication app, string title, IReadOnlyList<TuiField> fields, string accept = "Сохранить")
    {
        var readers = new Dictionary<string, Func<string>>();
        using var dialog = new TuiValidatedDialog(() =>
        {
            try
            {
                foreach (var field in fields.Where(field => field.Parameter is not null))
                    PluginParameterValidator.Validate(field.Parameter!, readers[field.Id]());
                return null;
            }
            catch (SonatryException error) { return error.Message; }
        })
        { Title = TuiWidgets.Safe(title), Width = Dim.Percent(85), Height = Math.Min(app.Screen.Height - 2, fields.Sum(FieldHeight) + 8), BorderStyle = LineStyle.Rounded };
        TuiTheme.Apply(dialog);
        var body = new View { Width = Dim.Fill(), Height = Dim.Fill(2), CanFocus = true };
        body.SetContentHeight(fields.Sum(FieldHeight));
        body.ViewportSettings |= ViewportSettingsFlags.HasVerticalScrollBar;
        dialog.Add(body);
        var row = 0;
        foreach (var field in fields)
        {
            var help = Help(field);
            var helpRows = help.Length > 0 ? 2 : 0;
            var label = new Label { X = 1, Y = row, Text = TuiWidgets.Safe(field.Label), Width = Dim.Fill(1), Height = 1 };
            TuiTheme.Apply(label, TuiTheme.Muted);
            body.Add(label);
            if (field.Multiline)
            {
                var text = TuiWidgets.Text(field.Value, editable: true);
                text.X = 1; text.Y = row + 1; text.Height = 8; text.Width = Dim.Fill(1);
                AddInput(body, text, helpRows); readers[field.Id] = () => text.Text;
            }
            else if (field.Parameter?.Kind == "boolean")
            {
                var input = new CheckBox { X = 1, Y = row + 1, Text = "Включено", Value = bool.TryParse(field.Value, out var value) && value ? CheckState.Checked : CheckState.UnChecked };
                AddInput(body, input, helpRows); readers[field.Id] = () => (input.Value == CheckState.Checked).ToString().ToLowerInvariant();
            }
            else
            {
                var choices = field.Choices ?? field.Parameter?.Choices;
                TextField input = choices is null ? new TextField { Secret = field.Secret } : Dropdown(choices, field.Value);
                input.X = 1; input.Y = row + 1; input.Width = Dim.Fill(1); input.Text = TuiWidgets.Safe(field.Value);
                AddInput(body, input, helpRows); readers[field.Id] = () => input.Text;
                if (field.Parameter?.Kind == "file")
                {
                    input.Width = Dim.Fill(17);
                    AddInput(body, TuiWidgets.Button("Выбрать файл", () =>
                    {
                        var path = File(app, false, field.Label);
                        if (path is not null) input.Text = path;
                    }, Pos.AnchorEnd(16), row + 1), helpRows);
                }
            }
            if (help.Length > 0) body.Add(new Label { X = 1, Y = row + (field.Multiline ? 9 : 2), Height = 2, Width = Dim.Fill(1), Text = TuiWidgets.Safe(help) });
            row += FieldHeight(field);
        }
        dialog.AddButton(TuiWidgets.PlainButton("Отмена"));
        var save = TuiWidgets.PlainButton(accept);
        TuiTheme.Apply(save, TuiTheme.Primary);
        dialog.AddButton(save);
        app.Run(dialog);
        return dialog.Canceled ? null : readers.ToDictionary(item => item.Key, item => item.Value());
    }

    internal static void AddInput(View body, View input, int helpRows = 0)
    {
        body.Add(input);
        input.HasFocusChanged += (_, _) =>
        {
            if (!input.HasFocus || body.Viewport.Height < 1) return;
            var scrollTop = body.Viewport.Y;
            if (input.Frame.Y < scrollTop) scrollTop = Math.Max(0, input.Frame.Y - 1);
            var bottom = Math.Min(body.GetContentHeight(), input.Frame.Bottom + helpRows);
            if (bottom > scrollTop + body.Viewport.Height) scrollTop = bottom - body.Viewport.Height;
            if (scrollTop != body.Viewport.Y) body.Viewport = body.Viewport with { Y = scrollTop };
        };
    }
    private static int FieldHeight(TuiField field) => (field.Multiline ? 10 : 3) + (Help(field).Length > 0 ? 2 : 0);
    private static string Help(TuiField field)
    {
        var parameter = field.Parameter;
        if (parameter is null) return "";
        var limits = parameter.Minimum is not null || parameter.Maximum is not null
            ? $"Допустимо: {parameter.Minimum?.ToString(CultureInfo.InvariantCulture) ?? "…"} — {parameter.Maximum?.ToString(CultureInfo.InvariantCulture) ?? "…"}." : "";
        return string.Join(' ', new[] { parameter.Help ?? "", limits }.Where(text => text.Length > 0));
    }
    public static DropDownList Dropdown(IReadOnlyList<string> values, string selected)
        => new() { Source = new ListWrapper<string>(new ObservableCollection<string>(values)), Value = selected, ReadOnly = true, Width = Dim.Fill() };
    public static void Show(IApplication app, string title, string content)
    {
        using var dialog = new Dialog { Title = TuiWidgets.Safe(title), Width = Dim.Percent(90), Height = Dim.Percent(85), BorderStyle = LineStyle.Rounded };
        TuiTheme.Apply(dialog);
        var text = TuiWidgets.Text(content); text.Height = Dim.Fill(2);
        dialog.Add(text);
        dialog.AddButton(TuiWidgets.PlainButton("Закрыть"));
        app.Run(dialog);
    }
    public static bool Confirm(IApplication app, string title, string message)
        => MessageBox.Query(app, title, TuiWidgets.Safe(message), "Отмена", "Да") == 1;
    public static string? Choose(IApplication app, string title, IReadOnlyList<string> choices, bool search = false, string? selected = null)
        => ChooseIndex(app, title, choices, search, selected) is { } index ? choices[index] : null;
    public static int? ChooseIndex(IApplication app, string title, IReadOnlyList<string> choices, bool search = false, string? initial = null)
    {
        using var dialog = new Dialog { Title = title, Width = Dim.Percent(65), Height = Math.Min(app.Screen.Height - 3, choices.Count + (search ? 11 : 9)), BorderStyle = LineStyle.Rounded };
        TuiTheme.Apply(dialog);
        var indices = Enumerable.Range(0, choices.Count).ToArray();
        var list = new ListView { X = 1, Y = search ? 3 : 1, Width = Dim.Fill(1), Height = Dim.Fill(1) };
        list.SetSource(new ObservableCollection<string>(choices));
        if (choices.Count > 0)
            list.Value = indices.FirstOrDefault(index => choices[index] == initial);
        if (search)
        {
            var input = new TextField { X = 1, Y = 1, Width = Dim.Fill(1) };
            input.TextChanged += (_, _) =>
            {
                indices = Enumerable.Range(0, choices.Count).Where(index => choices[index].Contains(input.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
                list.SetSource(new ObservableCollection<string>(indices.Select(index => choices[index])));
                if (indices.Length > 0) list.Value = 0;
            };
            input.Accepted += (_, _) => list.SetFocus();
            dialog.Add(input);
        }
        dialog.Add(list);
        dialog.AddButton(TuiWidgets.PlainButton("Отмена"));
        dialog.AddButton(TuiWidgets.PlainButton("Выбрать"));
        app.Run(dialog);
        var selected = list.Value ?? -1;
        return !dialog.Canceled && selected >= 0 && selected < indices.Length ? indices[selected] : null;
    }

    public static int[]? ChooseMany(IApplication app, string title, IReadOnlyList<string> choices,
        int selectedCount, int maximum)
    {
        var checks = choices.Select((choice, index) => new CheckBox
        {
            X = 1, Y = index, Text = TuiWidgets.Safe(choice),
            Value = index < selectedCount ? CheckState.Checked : CheckState.UnChecked
        }).ToArray();
        using var dialog = new TuiValidatedDialog(() => checks.Count(check => check.Value == CheckState.Checked) > maximum
            ? $"Выберите не больше {maximum} модулей." : null)
        {
            Title = TuiWidgets.Safe(title), Width = Dim.Percent(75),
            Height = Math.Min(app.Screen.Height - 2, checks.Length + 8), BorderStyle = LineStyle.Rounded
        };
        TuiTheme.Apply(dialog);
        var body = new View { Width = Dim.Fill(), Height = Dim.Fill(2), CanFocus = true };
        body.SetContentHeight(checks.Length);
        body.ViewportSettings |= ViewportSettingsFlags.HasVerticalScrollBar;
        dialog.Add(body);
        foreach (var check in checks) AddInput(body, check);
        dialog.AddButton(TuiWidgets.PlainButton("Отмена"));
        dialog.AddButton(TuiWidgets.PlainButton("Сохранить"));
        app.Run(dialog);
        return dialog.Canceled ? null : Enumerable.Range(0, checks.Length)
            .Where(index => checks[index].Value == CheckState.Checked).ToArray();
    }
    public static string? File(IApplication app, bool save, string title)
    {
        using FileDialog dialog = save ? new SaveDialog() : new OpenDialog { OpenMode = OpenMode.File, AllowsMultipleSelection = false };
        dialog.Title = title;
        dialog.Path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        TuiTheme.Apply(dialog);
        app.Run(dialog);
        return dialog.Canceled ? null : dialog.Path;
    }
}

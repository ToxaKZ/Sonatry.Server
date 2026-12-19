using System.Data;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public static class TuiWidgets
{
    public static FrameView Frame(string title, int y = 0)
    {
        var frame = new FrameView { Title = Safe(title), X = 0, Y = y, Width = Dim.Fill(), Height = Dim.Fill(), BorderStyle = LineStyle.Rounded };
        frame.Border.GetOrCreateView().SetScheme(TuiTheme.Accent);
        return frame;
    }
    public static TuiTextView Text(string text = "", bool editable = false) => new()
    { Text = Safe(text), ReadOnly = !editable, WordWrap = true, Width = Dim.Fill(), Height = Dim.Fill() };
    public static Button Button(string title, Action action, Pos? x = null, int y = 0, bool primary = false)
    {
        var button = PlainButton(title); button.X = x ?? 0; button.Y = y;
        TuiTheme.Apply(button, primary ? TuiTheme.Primary : TuiTheme.Accent);
        // Toolbar actions must not bubble to a modal dialog's default Close/Save button.
        button.Accepting += (_, args) => { args.Handled = true; action(); };
        return button;
    }
    public static Button PlainButton(string title) => new() { Text = "[ " + title + " ]", NoDecorations = true, ShadowStyle = ShadowStyles.None };
    public static void SetButtonText(Button button, string text)
    {
        var value = "[ " + text + " ]";
        if (button.Text != value) button.Text = value;
    }
    public static TableView Table(params string[] columns)
    {
        var view = new TableView
        {
            Width = Dim.Fill(), Height = Dim.Fill(), FullRowSelect = true, MultiSelect = false,
            Style = new TableStyle { ShowHorizontalHeaderOverline = false, ShowHorizontalHeaderUnderline = false,
                ShowVerticalCellLines = false, ShowVerticalHeaderLines = false, AlwaysShowHeaders = true }
        };
        SetRows(view, columns, []);
        return view;
    }
    public static void SetRows(TableView view, IReadOnlyList<string> columns, IEnumerable<string[]> rows)
    {
        var row = view.Value?.SelectedCell.Y ?? 0;
        var rowOffset = view.RowOffset;
        var columnOffset = view.ColumnOffset;
        var table = new DataTable();
        foreach (var column in columns) table.Columns.Add(column);
        foreach (var values in rows) table.Rows.Add(values.Select(value => (object)Safe(value)).ToArray());
        view.Table = new DataTableSource(table);
        if (table.Rows.Count > 0) view.SetSelection(0, Math.Min(row, table.Rows.Count - 1), false);
        view.RowOffset = rowOffset;
        view.ColumnOffset = columnOffset;
    }
    public static string Safe(string text) => TerminalPanelRenderer.Safe(text);
    public static string Time(TimeSpan value) => $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}";
    public static string Short(Guid id) => id.ToString()[..8];
}

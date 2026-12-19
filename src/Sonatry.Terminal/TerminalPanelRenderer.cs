using System.Globalization;
using System.Text;
using Sonatry.Presentation;

namespace Sonatry.Tui;

public static class TerminalPanelRenderer
{
    public static string Safe(string value) => new(value.Select(c => char.IsControl(c) && c is not ('\n' or '\t') ||
        char.GetUnicodeCategory(c) == UnicodeCategory.Format ? ' ' : c).ToArray());
    public static IReadOnlyList<string> Render(PanelSnapshot panel, int width = 80)
    {
        width = Math.Clamp(width, 40, 160);
        var lines = new List<string> { "┌ " + panel.Definition.Title };
        if (panel.Error is not null) lines.Add("  " + panel.Error);
        foreach (var block in panel.Content?.Blocks ?? [])
        {
            lines.Add("  " + block.Text);
            if (block.Kind == "table")
            {
                if (block.Columns is not null) lines.Add("  " + string.Join(" │ ", block.Columns));
                foreach (var row in block.Rows?.Take(8) ?? []) lines.Add("  " + string.Join(" │ ", row));
            }
            foreach (var series in block.Series ?? [])
            {
                var points = series.Points.TakeLast(Math.Min(60, width - 10)).ToArray();
                var minimum = block.Minimum ?? 0;
                var maximum = block.Maximum ?? points.Select(p => p.Y).DefaultIfEmpty(1).Max();
                maximum = maximum <= minimum ? minimum + 1 : maximum;
                const string bars = "▁▂▃▄▅▆▇█";
                var spark = new StringBuilder();
                foreach (var point in points) spark.Append(bars[Math.Clamp((int)Math.Round((point.Y - minimum) / (maximum - minimum) * 7), 0, 7)]);
                lines.Add("  " + spark + $" [{minimum:F0}…{maximum:F0}]");
                lines.Add("  " + series.Label);
            }
        }
        if (panel.Content?.Actions?.Count > 0) lines.Add("  Действия: " + string.Join(", ", panel.Content.Actions.Select(a => a.Label)));
        lines.Add("└");
        return lines.Select(line => Safe(line).Length > width ? Safe(line)[..(width - 1)] + "…" : Safe(line)).ToArray();
    }
}

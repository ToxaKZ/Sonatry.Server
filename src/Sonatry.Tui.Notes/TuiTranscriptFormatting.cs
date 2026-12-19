using System.Text;
using Wcwidth;

namespace Sonatry.Tui;

public static class TuiTranscriptFormatting
{
    public static IReadOnlyList<string> Wrap(string text, int width)
    {
        width = Math.Max(8, width);
        var lines = new List<string>();
        foreach (var paragraph in TuiWidgets.Safe(text).Replace('\t', ' ').Split('\n'))
        {
            var line = new StringBuilder();
            var columns = 0;
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var wordWidth = word.EnumerateRunes().Sum(rune => Math.Max(0, UnicodeCalculator.GetWidth(rune)));
                if (columns > 0 && columns + 1 + wordWidth > width) { lines.Add(line.ToString()); line.Clear(); columns = 0; }
                if (columns > 0) { line.Append(' '); columns++; }
                foreach (var rune in word.EnumerateRunes())
                {
                    var size = Math.Max(0, UnicodeCalculator.GetWidth(rune));
                    if (columns + size > width && columns > 0) { lines.Add(line.ToString()); line.Clear(); columns = 0; }
                    line.Append(rune.ToString()); columns += size;
                }
            }
            lines.Add(line.ToString());
        }
        return lines;
    }
}

using Sonatry.Tui;
using Wcwidth;
using Xunit;

namespace Sonatry.Tests;

public sealed class TerminalTextLayoutTests
{
    [Theory]
    [InlineData("Русский текст встречи и ещё одна реплика", 16)]
    [InlineData("СловоБезПробелов😀ЕщёТекст", 8)]
    [InlineData("English and 日本語 text", 12)]
    public void TranscriptWrapPreservesUnicodeAndFitsTerminalColumns(string text, int width)
    {
        var lines = TuiTranscriptFormatting.Wrap(text, width);

        Assert.Equal(text.Replace(" ", ""), string.Concat(lines).Replace(" ", ""));
        Assert.All(lines, line => Assert.True(line.EnumerateRunes().Sum(rune => Math.Max(0, UnicodeCalculator.GetWidth(rune))) <= width));
    }
}

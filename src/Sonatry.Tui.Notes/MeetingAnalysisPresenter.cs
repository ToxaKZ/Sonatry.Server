using System.Text.Json;

namespace Sonatry.Tui;

public static class MeetingAnalysisPresenter
{
    public static IReadOnlyList<string> Lines(AnalysisResult result)
    {
        var content = result.Artifact.Content.Deserialize<MeetingAnalysisContent>()
            ?? throw new SonatryException("invalid_analysis", "Не удалось прочитать сохранённый итог.");
        var lines = new List<string>
        {
            result.IsStale ? "Итог устарел: исходный транскрипт изменился." : "Проверьте предложения по исходным репликам.",
            "", "Содержание", content.Summary, "", "Решения"
        };
        lines.AddRange(content.Decisions.Select(item => "• " + item.Text + References(item.Sources)));
        lines.Add("\nЗадачи");
        lines.AddRange(content.Tasks.Select(item => $"• {item.Text} · {item.Owner ?? "исполнитель не указан"} · {item.Due ?? "срок не указан"}" + References(item.Sources)));
        lines.Add("\nОткрытые вопросы");
        lines.AddRange(content.OpenQuestions.Select(item => "• " + item.Text + References(item.Sources)));
        if (content.Conflicts.Count > 0)
        {
            lines.Add("\nПротиворечия");
            lines.AddRange(content.Conflicts.Select(item => "• " + item.Text + References(item.Sources)));
        }
        lines.Add("\nЦели");
        lines.AddRange(content.Goals.Select(item => $"• {item.Goal}: {item.Status}{(item.UserEdited ? " (исправлено пользователем)" : "")}" + References(item.Sources)));
        lines.Add("\nFollow-up черновик" + (content.FollowUpUserEdited ? " (исправлено пользователем)" : ""));
        lines.Add(content.FollowUp);
        return lines;
    }

    private static string References(IReadOnlyList<SourceReference> sources)
        => sources.Count == 0 ? "" : " [" + string.Join(", ", sources.Select(source => $"{source.SegmentId.ToString()[..8]} r{source.Revision}")) + "]";
}

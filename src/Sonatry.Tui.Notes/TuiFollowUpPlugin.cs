using Sonatry.Presentation;

namespace Sonatry.Tui;

public sealed class TuiFollowUpPlugin : ITuiPlugin
{
    public string Id => "follow-up";
    public string Title => "Follow-up встречи";
    public IReadOnlyList<TuiActionContribution> Actions { get; } =
    [
        new("open-follow-up", "Follow-up встречи",
            context => TuiPanelDialog.ShowAsync(context, new("follow-up", context.SessionId, Session: context.Session),
                "Follow-up встречи", ReviewText), CanExecute: context => context.Session?.State == SessionState.Completed)
    ];

    private static string ReviewText(PanelSnapshot panel)
        => panel.Error ?? string.Join("\n\n", panel.Content?.Blocks.Select(block => block.Text) ?? []);
}

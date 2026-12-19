namespace Sonatry.Tui;

public sealed class TuiRecognitionPreviewPlugin : ITuiPlugin
{
    public string Id => "recognition-preview";
    public string Title => "Режим подбора";
    public IReadOnlyList<TuiNavigationContribution> Navigation { get; } = [
        new("recognition-preview", "Подбор распознавания", context => new TuiRecognitionPreviewPage(context), 30,
            context => context.MayUse("control") && context.MayUse("configure"))
    ];
}

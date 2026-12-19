namespace Sonatry.Tui;

// Terminal.Gui 2.5 still ships TextView; bounded transcript/forms need no separate editor package.
#pragma warning disable CS0618
public sealed class TuiTextView : Terminal.Gui.Views.TextView;
#pragma warning restore CS0618

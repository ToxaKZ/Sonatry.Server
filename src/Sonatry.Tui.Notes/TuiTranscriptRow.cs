using Terminal.Gui.Drawing;

namespace Sonatry.Tui;

public sealed record TuiTranscriptRow(Guid? SegmentId, string Text, Scheme? Scheme = null);

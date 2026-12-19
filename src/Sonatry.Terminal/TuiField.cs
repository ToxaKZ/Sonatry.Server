using Sonatry.Configuration;

namespace Sonatry.Tui;

public sealed record TuiField(string Id, string Label, string Value = "", IReadOnlyList<string>? Choices = null,
    bool Secret = false, bool Multiline = false, PluginParameter? Parameter = null);

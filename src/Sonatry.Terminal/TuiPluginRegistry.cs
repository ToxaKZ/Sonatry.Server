namespace Sonatry.Tui;

public sealed class TuiPluginRegistry(Action<string, bool>? savePreference = null)
{
    private readonly List<ITuiPlugin> plugins = [];
    private readonly Dictionary<string, bool> enabled = new(StringComparer.Ordinal);
    public IReadOnlyList<ITuiPlugin> Plugins => plugins;
    public void Register(ITuiPlugin plugin, bool initiallyEnabled = true)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        if (plugins.Any(existing => existing.Id == plugin.Id)) throw new ArgumentException("Duplicate TUI plugin: " + plugin.Id);
        if (string.IsNullOrWhiteSpace(plugin.Id) || plugins.Count >= 32) throw new ArgumentException("A TUI needs stable module IDs and supports up to 32 modules.");
        Unique(plugin.Navigation.Select(item => item.Id), plugins.SelectMany(item => item.Navigation).Select(item => item.Id), "navigation");
        Unique(plugin.Panels.Select(item => item.Id), plugins.SelectMany(item => item.Panels).Select(item => item.Id), "panel");
        Unique(plugin.Tabs.Select(item => item.Id), plugins.SelectMany(item => item.Tabs).Select(item => item.Id), "tab");
        Unique(plugin.Annotations.Select(item => item.Id), plugins.SelectMany(item => item.Annotations).Select(item => item.Id), "annotation");
        Unique(plugin.InspectorSections.Select(item => item.Id), plugins.SelectMany(item => item.InspectorSections).Select(item => item.Id), "inspector section");
        Unique(plugin.Actions.Select(item => item.Id), plugins.SelectMany(item => item.Actions).Select(item => item.Id), "command");
        Unique(plugin.Statuses.Select(item => item.Id), plugins.SelectMany(item => item.Statuses).Select(item => item.Id), "status");
        plugins.Add(plugin);
        enabled.Add(plugin.Id, !plugin.CanDisable || initiallyEnabled);
    }
    public bool IsEnabled(string id) => enabled.GetValueOrDefault(id);
    public void SetEnabled(string id, bool value)
    {
        var plugin = plugins.FirstOrDefault(item => item.Id == id) ?? throw new ArgumentException("Unknown TUI module: " + id);
        if (!value && !plugin.CanDisable) throw new InvalidOperationException("This workspace module cannot be disabled.");
        if (enabled[id] == value) return;
        savePreference?.Invoke(id, value);
        enabled[id] = value;
    }
    public IReadOnlyList<ITuiPlugin> EnabledPlugins(TuiHostContext context)
        => plugins.Where(plugin => IsEnabled(plugin.Id) && plugin.IsAvailable(context)).ToArray();
    public IReadOnlyList<TuiNavigationContribution> Navigation => plugins.Where(plugin => IsEnabled(plugin.Id)).SelectMany(plugin => plugin.Navigation).OrderBy(item => item.Order).ToArray();
    public IReadOnlyList<TuiPanelContribution> Panels => plugins.Where(plugin => IsEnabled(plugin.Id)).SelectMany(plugin => plugin.Panels).OrderBy(item => item.Order).ToArray();
    public IReadOnlyList<TuiActionContribution> Actions => plugins.Where(plugin => IsEnabled(plugin.Id)).SelectMany(plugin => plugin.Actions).ToArray();
    public IReadOnlyList<TuiNavigationContribution> NavigationFor(TuiHostContext context) => EnabledPlugins(context).SelectMany(plugin => plugin.Navigation)
        .Where(item => item.IsAvailable?.Invoke(context) != false).OrderBy(item => item.Order).ToArray();
    public IReadOnlyList<TuiTabContribution> Tabs(TuiHostContext context) => EnabledPlugins(context).SelectMany(plugin => plugin.Tabs)
        .Where(tab => tab.IsAvailable?.Invoke(context) != false).OrderBy(tab => tab.Order).ToArray();
    public IReadOnlyList<TuiInspectorContribution> Inspector(TuiHostContext context) => EnabledPlugins(context).SelectMany(plugin => plugin.InspectorSections)
        .Where(section => section.IsAvailable?.Invoke(context) != false).OrderBy(section => section.Order).ToArray();
    public IReadOnlyList<TuiActionContribution> Commands(TuiHostContext context) => EnabledPlugins(context).SelectMany(plugin => plugin.Actions)
        .Where(action => action.CanExecute?.Invoke(context) != false && action.RequiredPermissions?.Any(permission => !context.MayUse(permission)) != true).ToArray();
    public IReadOnlyList<string> Annotate(TuiHostContext context, TranscriptSegment segment) => EnabledPlugins(context).SelectMany(plugin => plugin.Annotations)
        .Where(annotation => annotation.IsAvailable?.Invoke(context) != false).OrderBy(annotation => annotation.Order)
        .Select(annotation => annotation.Read(context, segment)).Where(text => !string.IsNullOrWhiteSpace(text)).Cast<string>().ToArray();
    public IReadOnlyList<string> Status(TuiHostContext context) => EnabledPlugins(context).SelectMany(plugin => plugin.Statuses)
        .Where(status => status.IsAvailable?.Invoke(context) != false).OrderBy(status => status.Order)
        .Select(status => status.Read(context)).Where(text => !string.IsNullOrWhiteSpace(text)).Cast<string>().ToArray();
    public IEnumerable<TuiPanelContribution> InRegion(string region, string? screen = null)
        => Panels.Where(panel => panel.Region == region && (panel.Screen is null || panel.Screen == screen));
    public IEnumerable<TuiPanelContribution> InRegion(TuiHostContext context, string region, string? screen = null)
        => EnabledPlugins(context).SelectMany(plugin => plugin.Panels).Where(panel => panel.Region == region && (panel.Screen is null || panel.Screen == screen)).OrderBy(panel => panel.Order);
    public IEnumerable<TuiActionContribution> ForScreen(string screen)
        => Actions.Where(action => action.Screen is null || action.Screen == screen);

    private static void Unique(IEnumerable<string> incoming, IEnumerable<string> existing, string kind)
    {
        var values = incoming.ToArray();
        if (values.Any(string.IsNullOrWhiteSpace) || values.Distinct(StringComparer.Ordinal).Count() != values.Length || values.Intersect(existing, StringComparer.Ordinal).Any())
            throw new ArgumentException("TUI " + kind + " IDs must be nonempty and unique.");
    }
}

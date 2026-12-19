using System.Collections.ObjectModel;
using System.Text.Json;
using Sonatry.Api;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

// The host owns layout and selection. Every workspace view and command comes from a UI module.
public sealed class TuiShell : Window
{
    private readonly FrameView sessionsFrame = TuiWidgets.Frame("Сессии");
    private readonly ListView sessions = new() { Id = "sonatry.sessions", CanFocus = true, Y = 4, Width = Dim.Fill(), Height = Dim.Fill(8), KeystrokeNavigator = null };
    private readonly View center = new() { CanFocus = true, Y = 5, Height = Dim.Fill(4) };
    private readonly View tabs = new() { CanFocus = true, X = 1, Y = 5, Width = Dim.Fill(1), Height = 1 };
    private readonly View content = new() { CanFocus = true, X = 1, Y = 7, Width = Dim.Fill(1), Height = Dim.Fill(2) };
    private readonly FrameView inspectorFrame = TuiWidgets.Frame("Инспектор");
    private readonly TuiTextView coreInspector = TuiWidgets.Text();
    private readonly Label title = new() { X = 2, Y = 2, Width = Dim.Fill(2), Height = 1 };
    private readonly Label subtitle = new() { X = 2, Y = 3, Width = Dim.Fill(2), Height = 1 };
    private readonly Label status = new() { X = 13, Width = Dim.Fill(1), Height = 1 };
    private readonly Label hint = new() { X = 2, Y = Pos.AnchorEnd(1), Width = Dim.Fill(2), Height = 1 };
    private readonly Label mode = new() { X = 1, Width = 10, Height = 1, Text = " NORMAL " };
    private readonly Label source = new() { X = 2, Y = Pos.AnchorEnd(1), Width = Dim.Fill(2), Height = 1 };
    private readonly Label connection = new() { X = Pos.AnchorEnd(35), Width = 34, Height = 1 };
    private readonly Label sessionState = new() { X = Pos.AnchorEnd(14), Width = 12, Height = 1 };
    private readonly View headerActions = new() { CanFocus = true, X = 40, Width = Dim.Fill(27), Height = 1 };
    private readonly Line leftDivider = new() { Y = 5, Orientation = Orientation.Vertical, Length = Dim.Fill(4) };
    private readonly Line rightDivider = new() { Y = 5, Orientation = Orientation.Vertical, Length = Dim.Fill(4) };
    private readonly Line tabDivider = new() { Y = 6, Length = Dim.Fill() };
    private readonly Line sourceDivider = new() { Y = Pos.AnchorEnd(2), Length = Dim.Fill() };
    private readonly Button moduleToggle;
    private readonly List<TuiPage> inspectorPages = [];
    private readonly List<Guid> sessionRows = [];
    private TuiPage? page;
    private TuiModalRunner? modals;
    private Guid? requestedSession;
    private string? customScreen;
    private string? displayedTab;
    private string contributionsFingerprint = "";
    private string sessionsFingerprint = "";
    private string? inspectorFingerprint;
    private bool changingSelection;
    private bool refreshing;
    private bool pageNeedsRefresh;
    private bool refreshAgain;
    private bool explicitRefreshPending;
    private bool closed;
    private bool focused;
    private bool inspectorExpanded;
    private int pageVersion;
    private int transcriptWindowVersion;
    private int? requestedSegmentPosition;
    private (int Width, int Height) size;
    private DateTimeOffset activityUntil;
    private readonly object refreshGate = new();
    private readonly CancellationTokenSource refreshLifetime = new();
    private CancellationTokenSource refreshSelection = new();
    private readonly Dictionary<ITuiPlugin, (Task Pending, CancellationTokenSource Cancellation)> pluginRefreshes = [];
    private int refreshGeneration;

    public TuiHostContext Context { get; }

    public TuiShell(TuiHostContext context)
    {
        Context = context; context.Host = this;
        Title = "Sonatry"; BorderStyle = Terminal.Gui.Drawing.LineStyle.None;
        Width = Dim.Fill(); Height = Dim.Fill(); CanFocus = true;
        TuiTheme.Apply(this);
        var top = new View { X = 1, Y = 1, Width = Dim.Fill(1), Height = 1 };
        var brand = new Label { X = 1, Text = "SONATRY", Width = 10, Height = 1 };
        var clientMode = new Label { X = 12, Text = Context.Backend.IsEmbedded ? "TUI / SDK" : "TUI / HTTP", Width = 15, Height = 1 };
        TuiTheme.Apply(top, TuiTheme.Pane); TuiTheme.Apply(brand, TuiTheme.PaneAccent); TuiTheme.Apply(clientMode, TuiTheme.PaneMuted);
        TuiTheme.Apply(connection, TuiTheme.PaneMuted); connection.Text = "● " + Context.Backend.ConnectionLabel;
        top.Add(brand, clientMode, connection);
        var tools = new View { CanFocus = true, X = 1, Y = 3, Width = Dim.Fill(1), Height = 1 };
        moduleToggle = FlatButton("[m] Модули", ShowModules);
        var focus = FlatButton("[z] Фокус", ToggleFocus, Pos.Right(moduleToggle) + 1);
        var commands = FlatButton("[:] Команды  Ctrl K", ShowCommands, Pos.AnchorEnd(24));
        tools.Add(moduleToggle, focus, headerActions, commands);
        sessionsFrame.BorderStyle = Terminal.Gui.Drawing.LineStyle.None;
        sessionsFrame.X = 1; sessionsFrame.Y = 5; sessionsFrame.Height = Dim.Fill(4);
        TuiTheme.Apply(sessionsFrame, TuiTheme.Pane); TuiTheme.Apply(sessions, TuiTheme.Pane);
        var sessionsHeading = new Label { X = 1, Text = "01 СЕССИИ", Width = Dim.Fill(1), Height = 1 };
        var workspaceLabel = new Label { X = 1, Y = 2, Text = "РАБОЧЕЕ ПРОСТРАНСТВО", Width = Dim.Fill(1), Height = 1 };
        var connectionInfo = TuiWidgets.Text("ПОДКЛЮЧЕНИЕ\n\n" + Context.Backend.ConnectionLabel);
        connectionInfo.X = 1; connectionInfo.Y = Pos.AnchorEnd(6); connectionInfo.Width = Dim.Fill(2); connectionInfo.Height = 5;
        TuiTheme.Apply(sessionsHeading, TuiTheme.PaneMuted); TuiTheme.Apply(workspaceLabel, TuiTheme.PaneMuted); TuiTheme.Apply(connectionInfo, TuiTheme.PaneMuted);
        sessionsFrame.Add(sessionsHeading, Divider(1), workspaceLabel, sessions, Divider(Pos.AnchorEnd(7)), connectionInfo);
        inspectorFrame.BorderStyle = Terminal.Gui.Drawing.LineStyle.None;
        inspectorFrame.Y = 5; inspectorFrame.Height = Dim.Fill(4); TuiTheme.Apply(inspectorFrame, TuiTheme.Pane);
        var inspectorHeading = new Label { X = 2, Text = "03 ИНСПЕКТОР", Width = Dim.Fill(2), Height = 1 };
        TuiTheme.Apply(inspectorHeading, TuiTheme.PaneMuted);
        coreInspector.X = 2; coreInspector.Y = 3; coreInspector.Width = Dim.Fill(2); coreInspector.Height = 8;
        TuiTheme.Apply(coreInspector, TuiTheme.Pane);
        inspectorFrame.Add(inspectorHeading, Divider(1), coreInspector);
        var workspaceHeading = new Label { X = 2, Text = "02 РАБОЧАЯ ОБЛАСТЬ", Width = Dim.Fill(16), Height = 1 };
        TuiTheme.Apply(workspaceHeading, TuiTheme.Accent); TuiTheme.Apply(sessionState, TuiTheme.Muted);
        TuiTheme.Apply(title, TuiTheme.Title); TuiTheme.Apply(subtitle, TuiTheme.Muted); TuiTheme.Apply(source, TuiTheme.Muted);
        TuiTheme.Apply(tabDivider, TuiTheme.Divider); TuiTheme.Apply(sourceDivider, TuiTheme.Divider);
        TuiTheme.Apply(leftDivider, TuiTheme.Divider); TuiTheme.Apply(rightDivider, TuiTheme.Divider);
        center.Add(workspaceHeading, sessionState, Divider(1), title, subtitle, tabs, tabDivider, content, sourceDivider, source);
        var bottom = new View { X = 1, Y = Pos.AnchorEnd(3), Width = Dim.Fill(1), Height = 1 };
        TuiTheme.Apply(bottom, TuiTheme.Pane); TuiTheme.Apply(status, TuiTheme.PaneMuted); TuiTheme.Apply(mode, TuiTheme.Mode);
        bottom.Add(mode, status); TuiTheme.Apply(hint, TuiTheme.Muted);
        hint.Text = "Tab фокус   j/k реплика   1–9 вкладки   m модули   z развернуть   Ctrl K команды   Ctrl Q выход";
        Add(top, Divider(2), tools, Divider(4), sessionsFrame, center, inspectorFrame, leftDivider, rightDivider,
            Divider(Pos.AnchorEnd(4)), bottom, Divider(Pos.AnchorEnd(2)), hint);
        sessions.RowRender += (_, args) => args.RowAttribute = sessionRows.ElementAtOrDefault(args.Row) == requestedSession
            ? TuiTheme.Pane.Focus : args.Row % 3 == 0 ? TuiTheme.PaneTitle.Normal : TuiTheme.PaneMuted.Normal;
        sessions.ValueChanged += (_, _) =>
        {
            var row = sessions.Value ?? -1;
            if (!changingSelection && row >= 0 && row < sessionRows.Count) SelectSession(sessionRows[row]);
        };
        sessions.Accepted += (_, _) => page?.SetFocus();
        KeyDown += (_, key) => { if (!key.Handled && App?.TopRunnableView == this && !IsEditing()) HandleWorkspaceKey(key); };
        Initialized += (_, _) =>
        {
            App!.Keyboard.KeyDown += HandleApplicationKey;
            Reflow(); Refresh();
            App!.AddTimeout(TimeSpan.FromSeconds(1), () => { Refresh(quiet: true); return !closed; });
            App.AddTimeout(TimeSpan.FromMilliseconds(200), () => { if (size != (Viewport.Width, Viewport.Height)) Reflow(); return !closed; });
        };
        Disposing += (_, _) =>
        {
            if (closed) return;
            closed = true; refreshLifetime.Cancel(); InvalidatePluginRefreshes(); refreshLifetime.Dispose();
            if (App is not null) App.Keyboard.KeyDown -= HandleApplicationKey;
            modals?.Dispose(); Context.Host = null;
        };
    }

    public void SelectSession(Guid id)
    {
        if (requestedSession == id && Context.Session?.Id == id && customScreen is null) return;
        customScreen = null; inspectorExpanded = false;
        ResetSelectedSession(id);
        Reflow();
        displayedTab = null;
        if (page is not null) { content.Remove(page); page.Detach(); page = null; pageVersion++; }
        UpdateInspector();
        Refresh();
    }

    internal void ForgetSession(Guid id)
    {
        if (requestedSession == id) ResetSelectedSession(null);
    }

    private void ResetSelectedSession(Guid? id)
    {
        InvalidatePluginRefreshes();
        requestedSession = id;
        transcriptWindowVersion++; requestedSegmentPosition = null;
        Context.Session = Context.Sessions.FirstOrDefault(session => session.Id == id);
        Context.Segments = []; Context.SelectedSegment = null; Context.FollowTail = true;
        Context.SegmentOffset = 0; contributionsFingerprint = ""; inspectorFingerprint = null;
    }

    public void SelectSegment(Guid? id)
    {
        InvalidatePluginRefreshes();
        Context.SelectedSegment = id is null ? null : Context.Segments.FirstOrDefault(segment => segment.SegmentId == id);
        if (id is not null) Context.FollowTail = false;
        inspectorFingerprint = null;
        if (refreshing) refreshAgain = true;
        Refresh(quiet: true);
    }

    public void SelectRelativeSegment(int direction)
    {
        if (Context.Segments.Count == 0) return;
        var index = Context.SelectedSegment is null ? -1 : Context.Segments.ToList().FindIndex(segment => segment.SegmentId == Context.SelectedSegment.SegmentId);
        if (index < 0) { SelectSegment((direction < 0 ? Context.Segments[^1] : Context.Segments[0]).SegmentId); return; }
        var target = Math.Clamp(Context.SegmentOffset + index + direction, 0, Math.Max(0, (Context.Session?.SegmentCount ?? 0) - 1));
        if (target >= Context.SegmentOffset && target < Context.SegmentOffset + Context.Segments.Count)
            SelectSegment(Context.Segments[target - Context.SegmentOffset].SegmentId);
        else LoadTranscriptWindow(Math.Max(0, target - (direction < 0 ? 79 : 0)), target);
    }

    public void NavigateTranscript(int offset) => LoadTranscriptWindow(offset, offset);
    private void LoadTranscriptWindow(int offset, int selectedPosition)
    {
        if (Context.Session is not { } session) return;
        InvalidatePluginRefreshes();
        Context.FollowTail = false;
        Context.SegmentOffset = Math.Clamp(offset, 0, Math.Max(0, session.SegmentCount - 1));
        requestedSegmentPosition = Math.Clamp(selectedPosition, Context.SegmentOffset, Context.SegmentOffset + 99);
        transcriptWindowVersion++;
        Refresh();
    }

    public void SelectTab(string id)
    {
        if (!Context.Registry.Tabs(Context).Any(tab => tab.Id == id)) return;
        InvalidatePluginRefreshes();
        Context.ActiveTabId = id; customScreen = null; inspectorExpanded = false; contributionsFingerprint = ""; Reflow();
        if (refreshing) refreshAgain = true;
        Refresh(quiet: true);
    }

    public void SetModuleEnabled(string id, bool enabled)
    {
        Context.Registry.SetEnabled(id, enabled);
        InvalidatePluginRefreshes();
        contributionsFingerprint = ""; inspectorFingerprint = null;
        if (refreshing) refreshAgain = true;
        Refresh(quiet: true);
    }

    public void Navigate(string id)
    {
        var navigation = Context.Registry.NavigationFor(Context).FirstOrDefault(item => item.Id == id)
            ?? throw new ArgumentException("Unknown TUI view: " + id);
        customScreen = id; ShowPage(navigation.Create(Context));
        title.Text = TuiWidgets.Safe(navigation.Title); subtitle.Text = ""; Refresh();
    }

    public void ShowPage(TuiPage view)
    {
        customScreen ??= "transient";
        inspectorExpanded = false;
        displayedTab = null;
        SetPage(view);
        tabs.Visible = false;
        tabDivider.Visible = false; source.Visible = false; sourceDivider.Visible = false;
        title.Text = TuiWidgets.Safe(string.IsNullOrWhiteSpace(view.Title) ? "Рабочее пространство" : view.Title);
        subtitle.Text = "";
        content.Y = 4;
        Reflow();
        refreshAgain = true;
    }

    public void ReturnToWorkspace()
    {
        customScreen = null;
        inspectorExpanded = false;
        contributionsFingerprint = "";
        Reflow();
        if (refreshing) refreshAgain = true;
        Refresh(quiet: true);
    }

    private void SetPage(TuiPage view)
    {
        InvalidatePluginRefreshes();
        var keepSessionFocus = sessions.HasFocus;
        pageVersion++;
        pageNeedsRefresh = true;
        if (page is not null) { content.Remove(page); page.Detach(); }
        page = view; page.X = 0; page.Y = 0; page.Width = Dim.Fill(); page.Height = Dim.Fill();
        content.Add(page);
        if (!keepSessionFocus) page.SetFocus();
    }

    public Task<object?> RunDialogAsync(IRunnable dialog) => (modals ??= new TuiModalRunner(App!)).RunAsync(dialog);
    public void SetStatus(string text)
    {
        activityUntil = DateTimeOffset.UtcNow.AddSeconds(4);
        var value = TuiWidgets.Safe(text); if (status.Text != value) status.Text = value;
    }

    public async void Perform(Func<Task> action, string activity = "Загрузка…")
    {
        SetStatus(activity);
        try { await action(); if (!closed) { SetStatus("Готово"); Refresh(quiet: true); } }
        catch (Exception error) { if (!closed) { SetStatus(error.Message); MessageBox.ErrorQuery(App!, "Sonatry", TuiWidgets.Safe(error.Message), "Закрыть"); } }
    }

    public async void Refresh(bool quiet = false)
    {
        if (closed) return;
        if (refreshing) { if (!quiet) explicitRefreshPending = true; return; }
        refreshing = true; var selectedBeforeLoad = requestedSession; var viewBeforeLoad = pageVersion;
        try
        {
            if (Context.Capabilities is null || !quiet) Context.Capabilities = await Context.Backend.CapabilitiesAsync();
            Context.Permissions = Context.Capabilities.Permissions?.ToHashSet(StringComparer.Ordinal);
            var current = await Context.Backend.SessionsAsync();
            if (closed) return;
            Context.Sessions = current;
            requestedSession ??= current.FirstOrDefault(session => session.State is SessionState.Running or SessionState.Starting)?.Id ?? current.FirstOrDefault()?.Id;
            UpdateSessions();
            if (requestedSession is { } id)
            {
                var snapshot = current.FirstOrDefault(session => session.Id == id);
                var offset = Context.Session?.Id == id && !Context.FollowTail ? Context.SegmentOffset : Math.Max(0, (snapshot?.SegmentCount ?? 0) - 100);
                var windowVersion = transcriptWindowVersion;
                TranscriptPage transcript;
                try { transcript = await Context.Backend.TranscriptAsync(id, offset, 100); }
                catch (SonatryException error) when (error.Code == "not_found" && requestedSession == id)
                {
                    ResetSelectedSession(null);
                    refreshAgain = true;
                    return;
                }
                if (requestedSession != id || windowVersion != transcriptWindowVersion || closed) { refreshAgain = true; return; }
                Context.Session = transcript.Session; Context.Segments = transcript.Segments; Context.SegmentOffset = offset;
                if (requestedSegmentPosition is { } position)
                {
                    Context.SelectedSegment = transcript.Segments.ElementAtOrDefault(position - offset);
                    requestedSegmentPosition = null; inspectorFingerprint = null;
                }
                else if (Context.SelectedSegment is { } segment)
                    Context.SelectedSegment = transcript.Segments.FirstOrDefault(item => item.SegmentId == segment.SegmentId) ?? (segment.SessionId == id ? segment : null);
            }
            var loadedSession = Context.SessionId;
            var generation = refreshGeneration;
            foreach (var plugin in Context.Registry.EnabledPlugins(Context))
            {
                try { await RefreshPluginAsync(plugin, generation); }
                catch (OperationCanceledException) when (closed || generation != refreshGeneration) { }
                catch (Exception error) { SetStatus(plugin.Title + ": " + error.Message); }
                if (closed) return;
                if (generation != refreshGeneration) { refreshAgain = true; return; }
            }
            if (closed) return;
            if (requestedSession != loadedSession) { refreshAgain = true; return; }
            UpdateContributions(); UpdateInspector();
            var currentPage = page;
            if (currentPage is not null && (currentPage.Live || pageNeedsRefresh || !quiet))
            {
                pageNeedsRefresh = false;
                await currentPage.RefreshAsync();
            }
            if (requestedSession != loadedSession || currentPage != page) { refreshAgain = true; return; }
            if (customScreen is null)
                foreach (var inspector in inspectorPages.ToArray()) if (!inspector.Detached) await inspector.RefreshAsync();
            if (customScreen is null)
            {
                var heading = TuiWidgets.Safe(Context.Session?.Title ?? "Рабочее пространство");
                if (title.Text != heading) title.Text = heading;
                var description = Context.Session is { } session ? $"{StateLabel(session.State)} · {session.Profile.Id} · {session.SegmentCount} реплик" : "Выберите сессию или начните новую встречу";
                if (subtitle.Text != description) subtitle.Text = description;
                var stateText = Context.Session is { } selected ? StateTag(selected.State) : "";
                if (sessionState.Text != stateText) sessionState.Text = stateText;
                var sourceText = Context.Segments.Count == 0 ? "Транскрипт" :
                    $"Реплики {Context.SegmentOffset + 1}–{Context.SegmentOffset + Context.Segments.Count} из {Context.Session?.SegmentCount} · {(Context.FollowTail ? "Автопрокрутка" : "Чтение истории")}";
                if (source.Text != sourceText) source.Text = sourceText;
            }
            var modeText = Context.FollowTail ? " NORMAL " : " READ ";
            if (mode.Text != modeText) mode.Text = modeText;
            if (!quiet) SetStatus(Context.Backend.ConnectionLabel);
            else if (DateTimeOffset.UtcNow >= activityUntil)
            {
                var message = string.Join(" · ", Context.Registry.Status(Context));
                if (message.Length == 0) message = Context.Backend.ConnectionLabel;
                message = TuiWidgets.Safe(message);
                if (status.Text != message) status.Text = message;
            }
        }
        catch (Exception error) { if (!closed) { SetStatus(error.Message); if (!quiet) MessageBox.ErrorQuery(App!, "Sonatry", TuiWidgets.Safe(error.Message), "Закрыть"); } }
        finally
        {
            refreshing = false;
            if (!closed && (explicitRefreshPending || refreshAgain || viewBeforeLoad != pageVersion ||
                selectedBeforeLoad is not null && requestedSession != selectedBeforeLoad))
            {
                var quietAgain = !explicitRefreshPending;
                explicitRefreshPending = false;
                refreshAgain = false;
                Refresh(quiet: quietAgain);
            }
        }
    }

    private void InvalidatePluginRefreshes()
    {
        CancellationTokenSource previous;
        lock (refreshGate)
        {
            refreshGeneration++;
            previous = refreshSelection;
            if (!closed) refreshSelection = new();
        }
        previous.Cancel(); previous.Dispose();
    }

    private async Task RefreshPluginAsync(ITuiPlugin plugin, int generation)
    {
        Task pending;
        CancellationTokenSource cancellation;
        lock (refreshGate)
        {
            if (closed || generation != refreshGeneration) return;
            if (pluginRefreshes.TryGetValue(plugin, out var previous) && !previous.Pending.IsCompleted) return;
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(refreshLifetime.Token, refreshSelection.Token);
            cancellation.CancelAfter(TimeSpan.FromSeconds(5));
            try { pending = plugin.RefreshAsync(Context, cancellation.Token); }
            catch { cancellation.Dispose(); throw; }
            pluginRefreshes[plugin] = (pending, cancellation);
        }
        try { await pending.WaitAsync(cancellation.Token); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested && !closed && generation == refreshGeneration)
        { throw new TimeoutException("Модуль не завершил обновление за 5 секунд."); }
        finally { _ = ObservePluginRefreshAsync(pending, cancellation, generation); }
    }

    private async Task ObservePluginRefreshAsync(Task pending, CancellationTokenSource cancellation, int generation)
    {
        try { await pending; }
        catch (Exception) { /* The refresh reports errors; retain unfinished work to prevent overlapping calls. */ }
        finally
        {
            cancellation.Dispose();
            if (!closed && generation != refreshGeneration) { refreshAgain = true; Refresh(quiet: true); }
        }
    }

    public void ShowModules()
    {
        while (!closed)
        {
            var modules = Context.Registry.Plugins.Where(plugin => plugin.CanDisable && plugin.IsAvailable(Context)).ToArray();
            var navigation = Context.Registry.NavigationFor(Context);
            var choices = modules.Select(plugin => $"{(Context.Registry.IsEnabled(plugin.Id) ? "[вкл]" : "[выкл]")} {plugin.Title}")
                .Concat(navigation.Select(item => item.Title)).ToArray();
            var choice = TuiForms.ChooseIndex(App!, "Модули и настройки", choices);
            if (choice is null) return;
            var index = choice.Value;
            if (index < modules.Length)
            {
                var module = modules[index];
                try { SetModuleEnabled(module.Id, !Context.Registry.IsEnabled(module.Id)); }
                catch (IOException error) { MessageBox.ErrorQuery(App!, "Настройки интерфейса", TuiWidgets.Safe(error.Message), "Закрыть"); }
                catch (UnauthorizedAccessException error) { MessageBox.ErrorQuery(App!, "Настройки интерфейса", TuiWidgets.Safe(error.Message), "Закрыть"); }
            }
            else { Navigate(navigation[index - modules.Length].Id); return; }
        }
    }

    public void ShowCommands()
    {
        var commands = Context.Registry.Commands(Context).ToArray();
        var navigation = Context.Registry.NavigationFor(Context).ToArray();
        var tabsAvailable = Context.Registry.Tabs(Context).ToArray();
        var choices = commands.Select(command => command.Label?.Invoke(Context) ?? command.Title)
            .Concat(tabsAvailable.Select(tab => "Открыть: " + tab.Title)).Concat(navigation.Select(item => item.Title))
            .Concat(["Выбрать сессию", "Показать инспектор", "Развернуть рабочую область", "Модули и настройки"]).ToArray();
        var choice = TuiForms.ChooseIndex(App!, "Найти команду", choices, search: true);
        if (choice is null) return;
        var index = choice.Value;
        if (index < commands.Length) Perform(() => ExecuteAsync(commands[index]));
        else if (index < commands.Length + tabsAvailable.Length) SelectTab(tabsAvailable[index - commands.Length].Id);
        else if (index < commands.Length + tabsAvailable.Length + navigation.Length) Navigate(navigation[index - commands.Length - tabsAvailable.Length].Id);
        else switch (index - commands.Length - tabsAvailable.Length - navigation.Length)
        {
            case 0: ShowSessions(); break;
            case 1: ToggleInspector(); break;
            case 2: ToggleFocus(); break;
            case 3: ShowModules(); break;
        }
    }

    private void ShowSessions()
    {
        var choices = Context.Sessions.Select(session => TuiWidgets.Safe(session.Title) + " · " + StateLabel(session.State)).ToArray();
        if (TuiForms.ChooseIndex(App!, "Выбрать сессию", choices, search: true) is { } index) SelectSession(Context.Sessions[index].Id);
    }

    private Task ExecuteAsync(TuiActionContribution command)
    {
        if (!Context.Registry.Commands(Context).Any(item => item.Id == command.Id)) return Task.CompletedTask;
        if (command.RequiresConfirmation && !TuiForms.Confirm(App!, command.Title, "Выполнить выбранное действие?")) return Task.CompletedTask;
        return command.Execute(Context);
    }

    private void UpdateSessions()
    {
        var fingerprint = requestedSession + JsonSerializer.Serialize(Context.Sessions.Select(session => new { session.Id, session.Title, session.State }));
        changingSelection = true;
        if (fingerprint != sessionsFingerprint)
        {
            sessionsFingerprint = fingerprint; sessionRows.Clear(); var labels = new List<string>();
            foreach (var session in Context.Sessions)
            {
                var marker = session.Id == requestedSession ? "│ " : "  ";
                labels.Add(marker + TuiWidgets.Safe(session.Title)); labels.Add(marker + StateTag(session.State) + "  " + session.CreatedAt.ToLocalTime().ToString("HH:mm")); labels.Add(marker);
                sessionRows.AddRange([session.Id, session.Id, session.Id]);
            }
            sessions.SetSource(new ObservableCollection<string>(labels));
        }
        var selected = sessionRows.IndexOf(requestedSession ?? Guid.Empty);
        if (selected >= 0 && sessionRows.ElementAtOrDefault(sessions.Value ?? -1) != requestedSession) sessions.Value = selected;
        changingSelection = false;
    }

    private void UpdateContributions()
    {
        var available = Context.Registry.Tabs(Context);
        if (!available.Any(tab => tab.Id == Context.ActiveTabId)) Context.ActiveTabId = available.FirstOrDefault(tab => tab.IsDefault)?.Id ?? available.FirstOrDefault()?.Id;
        var commands = Context.Registry.Commands(Context).Where(command => command.ShowInHeader).ToArray();
        var fingerprint = string.Join('|', available.Select(tab => tab.Id + tab.Title)) + Context.ActiveTabId + customScreen +
            string.Join('|', commands.Select(command => command.Id + (command.Label?.Invoke(Context) ?? command.Title)));
        if (fingerprint == contributionsFingerprint) return;
        contributionsFingerprint = fingerprint;
        var count = Context.Registry.Plugins.Count(plugin => plugin.IsAvailable(Context));
        moduleToggle.Text = $" [m] Модули {Context.Registry.EnabledPlugins(Context).Count}/{count} ";
        Clear(tabs); View? previous = null;
        for (var index = 0; index < available.Count; index++)
        {
            var tab = available[index];
            var button = FlatButton($"{index + 1} {tab.Title}", () => SelectTab(tab.Id), previous is null ? 0 : Pos.Right(previous) + 1, primary: tab.Id == Context.ActiveTabId);
            tabs.Add(button); previous = button;
        }
        Clear(headerActions); previous = null;
        foreach (var command in commands)
        {
            var button = FlatButton(command.Label?.Invoke(Context) ?? command.Title, () => Perform(() => ExecuteAsync(command)), previous is null ? 0 : Pos.Right(previous) + 1, primary: true);
            headerActions.Add(button); previous = button;
        }
        if (customScreen is null)
        {
            tabs.Visible = true; tabDivider.Visible = true; source.Visible = true; sourceDivider.Visible = true; content.Y = 7;
            var tab = available.FirstOrDefault(item => item.Id == Context.ActiveTabId);
            if (tab is not null && (displayedTab != tab.Id || page is null || page.Detached))
            {
                displayedTab = tab.Id;
                SetPage(tab.Create(Context));
            }
        }
    }

    private void UpdateInspector()
    {
        if (customScreen is not null) return;
        var text = Context.SelectedSegment is { } segment
            ? $"РЕПЛИКА {TuiWidgets.Time(segment.Start)}\n\nИсточник: {Context.DescribeTrack(segment.TrackId)}\n{(segment.IsFinal ? "✓ Финальный текст" : "… Промежуточный текст")}\nЯзык: {segment.Language}\nРевизия: {segment.Revision}"
            : Context.Session is { } session ? $"СЕССИЯ\n\n{StateLabel(session.State)}\nДорожек: {session.Tracks.Count}\nРеплик: {session.SegmentCount}\n\nВыберите реплику для подробностей" : "Выберите сессию";
        if (coreInspector.Text != text) coreInspector.Text = TuiWidgets.Safe(text);
        var sections = Context.Registry.Inspector(Context);
        var fingerprint = string.Join('|', sections.Select(section => section.Id));
        if (fingerprint == inspectorFingerprint) return;
        inspectorFingerprint = fingerprint;
        foreach (var inspector in inspectorPages)
        {
            var owner = inspector.SuperView;
            owner?.Remove(inspector); inspector.Detach();
            if (owner is not null) { inspectorFrame.Remove(owner); owner.Dispose(); }
        }
        inspectorPages.Clear(); var row = 11;
        foreach (var section in sections)
        {
            var frame = new View { CanFocus = true, Y = row, Width = Dim.Fill(), Height = section.Height };
            TuiTheme.Apply(frame, TuiTheme.Pane);
            var label = new Label { X = 2, Y = 1, Width = Dim.Fill(2), Height = 1, Text = TuiWidgets.Safe(section.Title.ToUpperInvariant()) };
            TuiTheme.Apply(label, TuiTheme.PaneMuted);
            var view = section.Create(Context); view.X = 2; view.Y = 3; view.Width = Dim.Fill(2); view.Height = Dim.Fill();
            frame.Add(Divider(0), label, view); inspectorFrame.Add(frame);
            inspectorPages.Add(view); row += section.Height;
        }
    }

    private void ToggleFocus() { focused = !focused; inspectorExpanded = false; Reflow(); }
    private void ToggleInspector()
    {
        if (customScreen is not null) return;
        inspectorExpanded = !inspectorExpanded; Reflow();
        if (inspectorExpanded) inspectorFrame.SetFocus(); else page?.SetFocus();
    }
    private void Reflow()
    {
        size = (Viewport.Width, Viewport.Height);
        var left = !focused && !inspectorExpanded && size.Width >= 88 ? Math.Clamp((size.Width - 2) / 5, 20, 30) : 0;
        var right = inspectorExpanded ? Math.Max(size.Width - 2, 1) : customScreen is null && !focused && size.Width >= 120 ? Math.Clamp((size.Width - 2) * 23 / 100, 26, 38) : 0;
        sessionsFrame.Visible = left > 0; sessionsFrame.Width = Math.Max(left, 1);
        inspectorFrame.Visible = right > 0; inspectorFrame.X = Pos.AnchorEnd(Math.Max(right, 1) + 1); inspectorFrame.Width = Math.Max(right, 1);
        leftDivider.Visible = left > 0; leftDivider.X = left + 1;
        rightDivider.Visible = right > 0 && !inspectorExpanded; rightDivider.X = Pos.Left(inspectorFrame) - 1;
        headerActions.Visible = size.Width >= 100;
        center.Visible = !inspectorExpanded;
        center.X = left > 0 ? left + 2 : 1; center.Width = Dim.Fill(right > 0 ? right + 2 : 1);
    }

    private void HandleApplicationKey(object? sender, Key key)
    {
        if (closed || key.Handled || App?.TopRunnableView != this) return;
        if (key == Key.K.WithCtrl) { ShowCommands(); key.Handled = true; }
        else if (key == Key.Q.WithCtrl) { RequestStop(); key.Handled = true; }
        else if (customScreen is null && !IsEditing()) HandleWorkspaceKey(key);
    }

    private void HandleWorkspaceKey(Key key)
    {
        if (key == Key.K.WithCtrl || key == new Key(':')) { ShowCommands(); key.Handled = true; return; }
        if (key == Key.Q.WithCtrl) { RequestStop(); key.Handled = true; return; }
        if (key == Key.F5) { Refresh(); key.Handled = true; return; }
        if (key == Key.M) { ShowModules(); key.Handled = true; return; }
        if (key == Key.S) { ShowSessions(); key.Handled = true; return; }
        if (key == Key.I) { ToggleInspector(); key.Handled = true; return; }
        if (key == Key.Z) { ToggleFocus(); key.Handled = true; return; }
        if (key == Key.J || key == Key.K) { SelectRelativeSegment(key == Key.J ? 1 : -1); key.Handled = true; return; }
        if (key == Key.Esc)
        {
            if (customScreen is not null) ReturnToWorkspace();
            else if (inspectorExpanded) ToggleInspector();
            else SelectSegment(null);
            key.Handled = true;
            return;
        }
        var available = Context.Registry.Tabs(Context);
        for (var index = 0; index < Math.Min(9, available.Count); index++)
            if (key == new Key((char)('1' + index))) { SelectTab(available[index].Id); key.Handled = true; return; }
        foreach (var command in Context.Registry.Commands(Context))
            if (command.Shortcut is not null && Key.TryParse(command.Shortcut, out var shortcut) && key == shortcut)
            { Perform(() => ExecuteAsync(command)); key.Handled = true; return; }
    }

#pragma warning disable CS0618
    private bool IsEditing() => MostFocused is TextField or TextView { ReadOnly: false };
#pragma warning restore CS0618

    private static Line Divider(Pos y)
    {
        var line = new Line { Y = y, Length = Dim.Fill() };
        TuiTheme.Apply(line, TuiTheme.Divider);
        return line;
    }

    private static Button FlatButton(string label, Action action, Pos? x = null, bool primary = false)
    {
        var button = new Button { Text = " " + label + " ", X = x ?? 0, NoDecorations = true, ShadowStyle = Terminal.Gui.ViewBase.ShadowStyles.None };
        TuiTheme.Apply(button, primary ? TuiTheme.Primary : TuiTheme.Accent);
        button.Accepting += (_, args) => { args.Handled = true; action(); };
        return button;
    }

    private static string StateTag(SessionState state) => state switch
    { SessionState.Running => "● LIVE", SessionState.Starting => "… START", SessionState.Stopping => "… STOP", SessionState.Completed => "✓ DONE", SessionState.Failed => "! ERROR", _ => "○ STOP" };

    private static string StateLabel(SessionState state) => state switch
    { SessionState.Running => "● Идёт запись", SessionState.Starting => "… Подключение", SessionState.Stopping => "… Завершение", SessionState.Completed => "✓ Завершена", SessionState.Failed => "! Ошибка", _ => "○ Прервана" };
    private static void Clear(View owner) { foreach (var view in owner.SubViews.ToArray()) { owner.Remove(view); view.Dispose(); } }
}

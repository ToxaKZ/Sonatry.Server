using System.Globalization;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Configuration;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiRecognitionPreviewPage : TuiPage
{
    private readonly Label source = new() { X = 1, Y = 1, Width = Dim.Fill(1), Height = 1 };
    private readonly Label feedback = new() { X = 1, Y = Pos.AnchorEnd(2), Width = Dim.Fill(1), Height = 2 };
    private readonly TableView modules = TuiWidgets.Table("Модуль", "Вкл", "Тип");
    private readonly TableView history = TuiWidgets.Table("№", "Время, мс", "Результат");
    private readonly TuiTextView original = TuiWidgets.Text();
    private readonly TuiTextView candidate = TuiWidgets.Text();
    private readonly FrameView candidateFrame;
    private readonly Button run;
    private readonly Button cancel;
    private readonly Button save;
    private readonly Button toggle;
    private readonly List<Button> editors = [];
    private readonly List<RecognitionPreviewResult> results = [];
    private ConfigurationSnapshot? baseline;
    private HostConfiguration? draft;
    private string[] moduleIds = [];
    private string profileId = "";
    private string path = "";
    private double start;
    private double duration = 15;
    private bool rendering;
    private CancellationTokenSource? cancellation;

    public TuiRecognitionPreviewPage(TuiHostContext context) : base(context)
    {
        Title = "Подбор распознавания";
        var audio = EditButton("Аудио", ChooseAudioAsync, 0, 3);
        var excerpt = EditButton("Фрагмент", EditExcerptAsync, Pos.Right(audio), 3);
        var profile = EditButton("Профиль", EditProfileAsync, Pos.Right(excerpt), 3);
        run = TuiWidgets.Button("Прогон", () => Context.Perform(RunAsync, "Распознавание фрагмента…"), Pos.Right(profile), 3, primary: true);
        cancel = TuiWidgets.Button("Стоп", () => cancellation?.Cancel(), Pos.Right(run), 3);
        save = TuiWidgets.Button("Сохранить", () => Context.Perform(SaveAsync), Pos.Right(cancel), 3);

        var left = new View { Y = 5, Width = Dim.Percent(34), Height = Dim.Fill(3) };
        var moduleFrame = TuiWidgets.Frame("Черновик модулей");
        moduleFrame.Height = Dim.Percent(65);
        var edit = EditButton("Опции", EditModuleAsync);
        toggle = EditButton("Вкл", ToggleModuleAsync, Pos.Right(edit));
        var add = EditButton("+", AddModuleAsync, Pos.Right(toggle));
        modules.Y = 2;
        moduleFrame.Add(edit, toggle, add, modules);
        modules.ValueChanged += (_, _) => UpdateControls();

        var historyFrame = TuiWidgets.Frame("Прогоны");
        historyFrame.Y = Pos.Bottom(moduleFrame);
        historyFrame.Height = Dim.Fill();
        historyFrame.Add(history);
        history.ValueChanged += (_, _) => SelectResult();
        left.Add(moduleFrame, historyFrame);

        var comparison = new View { X = Pos.Right(left) + 1, Y = 5, Width = Dim.Fill(), Height = Dim.Fill(3) };
        var originalFrame = TuiWidgets.Frame("Первый прогон");
        originalFrame.Height = Dim.Percent(50);
        originalFrame.Add(original);
        candidateFrame = TuiWidgets.Frame("Текущий вариант");
        candidateFrame.Y = Pos.Bottom(originalFrame);
        candidateFrame.Height = Dim.Fill();
        candidateFrame.Add(candidate);
        comparison.Add(originalFrame, candidateFrame);
        Add(source, audio, excerpt, profile, run, cancel, save, left, comparison, feedback);
        UpdateControls();
    }

    private Button EditButton(string label, Func<Task> action, Pos? x = null, int y = 0)
    {
        var button = TuiWidgets.Button(label, () => Context.Perform(action), x, y);
        editors.Add(button);
        return button;
    }

    public override async Task RefreshAsync()
    {
        if (baseline is not null) return;
        var snapshot = await Backend.ConfigurationAsync();
        if (Detached) return;
        baseline = snapshot;
        draft = ConfigurationStore.Snapshot(snapshot.Configuration);
        profileId = draft.ActiveProfile;
        feedback.Text = "Выберите WAV и диапазон. Правки находятся в черновике до сохранения варианта.";
        RenderModules();
    }

    private Task ChooseAudioAsync()
    {
        var selected = TuiForms.File(App!, false, "WAV для подбора");
        if (selected is null) return Task.CompletedTask;
        path = selected;
        start = 0;
        ClearResults();
        UpdateControls();
        return Task.CompletedTask;
    }

    private Task EditExcerptAsync()
    {
        var values = TuiForms.Edit(App!, "Аудиофрагмент", [
            new("start", "Начало, секунды", start.ToString(CultureInfo.InvariantCulture),
                Parameter: new("start", "Начало", Kind: "decimal", Minimum: 0)),
            new("duration", "Длительность, секунды", duration.ToString(CultureInfo.InvariantCulture),
                Parameter: new("duration", "Длительность", Kind: "decimal", Minimum: 0.001, Maximum: 120))
        ]);
        if (values is null) return Task.CompletedTask;
        start = double.Parse(values["start"], CultureInfo.InvariantCulture);
        duration = double.Parse(values["duration"], CultureInfo.InvariantCulture);
        ClearResults();
        UpdateControls();
        return Task.CompletedTask;
    }

    private Task EditProfileAsync()
    {
        if (draft is null || baseline is null) return Task.CompletedTask;
        var selected = TuiForms.Choose(App!, "Профиль", draft.Profiles.Keys.ToArray(), selected: profileId);
        if (selected is null) return Task.CompletedTask;
        var profile = draft.Profiles[selected];
        var recognizers = Instances("recognizer");
        var segmenters = Instances("segmenter");
        var values = TuiForms.Edit(App!, "Параметры профиля", [
            new("recognizer", "Распознавание", profile.RecognizerId, recognizers),
            new("segmenter", "Сегментация", profile.SegmenterId, segmenters),
            new("language", "Язык", profile.Language),
            new("chunk", "Длина блока, секунды", profile.ChunkSeconds.ToString(CultureInfo.InvariantCulture),
                Parameter: new("chunk", "Длина блока", Kind: "integer", Minimum: 1, Maximum: 30)),
            new("pipeline", "Граф обработки (JSON)", JsonSerializer.Serialize(profile.Pipeline, ConfigurationStore.JsonOptions), Multiline: true)
        ]);
        if (values is null) return Task.CompletedTask;
        draft.Profiles[selected] = profile with
        {
            RecognizerId = values["recognizer"],
            SegmenterId = values["segmenter"],
            Language = values["language"],
            ChunkSeconds = int.Parse(values["chunk"], CultureInfo.InvariantCulture),
            Pipeline = JsonSerializer.Deserialize<PipelineDefinition>(values["pipeline"], ConfigurationStore.JsonOptions)
        };
        profileId = selected;
        draft = draft with { ActiveProfile = selected };
        UpdateControls();
        return Task.CompletedTask;
    }

    private string[] Instances(string category) => draft!.Plugins.Where(item => item.Value.Enabled &&
        baseline!.PluginTypes.Any(definition => definition.Type == item.Value.Type && definition.ProvidesCapability(category)))
        .Select(item => item.Key).ToArray();

    private async Task EditModuleAsync()
    {
        if (draft is null || baseline is null || SelectedModule() is not { } id) return;
        var instance = draft.Plugins[id];
        var definition = baseline.PluginTypes.SingleOrDefault(type => type.Type == instance.Type);
        if (definition is null || definition.Parameters.Count == 0)
        {
            feedback.Text = "У выбранного модуля нет параметров.";
            return;
        }
        var names = definition.Parameters.Any(parameter => parameter.Kind == "credential") ? await Backend.CredentialsAsync() : [];
        if (Detached) return;
        var fields = definition.Parameters.Select(parameter => new TuiField(parameter.Key, parameter.Description,
            instance.Settings.GetValueOrDefault(parameter.Key, parameter.Default),
            parameter.Kind == "credential" ? ["", .. names] : null, Parameter: parameter)).ToArray();
        var values = TuiForms.Edit(App!, id, fields);
        if (values is null) return;
        draft.Plugins[id] = instance with { Settings = values };
        RenderModules();
    }

    private Task ToggleModuleAsync()
    {
        if (draft is not null && SelectedModule() is { } id)
        {
            var instance = draft.Plugins[id];
            draft.Plugins[id] = instance with { Enabled = !instance.Enabled };
            RenderModules();
        }
        return Task.CompletedTask;
    }

    private Task AddModuleAsync()
    {
        if (baseline is null || draft is null) return Task.CompletedTask;
        var types = baseline.PluginTypes.Select(type => type.Type).ToArray();
        var values = TuiForms.Edit(App!, "Добавить модуль в черновик", [
            new("id", "Имя экземпляра"), new("type", "Тип", types[0], types)
        ]);
        if (values is null) return Task.CompletedTask;
        var id = values["id"];
        if (!ConfigurationStore.ValidId(id) || draft.Plugins.ContainsKey(id))
            throw new SonatryException("invalid_plugin", "Укажите новое допустимое имя модуля.");
        var definition = baseline.PluginTypes.Single(type => type.Type == values["type"]);
        draft.Plugins[id] = new(definition.Type, true, definition.Parameters.ToDictionary(parameter => parameter.Key, parameter => parameter.Default));
        RenderModules();
        return Task.CompletedTask;
    }

    private async Task RunAsync()
    {
        if (draft is null || baseline is null || path.Length == 0 || cancellation is not null) return;
        using var source = new CancellationTokenSource();
        cancellation = source;
        UpdateControls();
        feedback.Text = "Распознавание выбранного фрагмента…";
        try
        {
            var options = new RecognitionPreviewOptions(ConfigurationStore.Snapshot(draft), profileId, start, duration,
                baseline.Revision ?? ConfigurationStore.Revision(baseline.Configuration));
            var result = await Backend.PreviewAsync(path, options, source.Token);
            if (Detached) return;
            if (results.Count > 0 && result.AudioHash != results[0].AudioHash) ClearResults();
            results.Add(result);
            if (results.Count > 8) results.RemoveAt(1);
            rendering = true;
            TuiWidgets.SetRows(history, ["№", "Время, мс", "Результат"], results.Select((item, index) =>
                new[] { (index + 1).ToString(), item.ElapsedMilliseconds.ToString(), item.Transcript.Session.State == SessionState.Completed ? "Готово" : "Ошибка" }));
            history.SetSelection(0, results.Count - 1, false);
            history.RowOffset = Math.Max(0, results.Count - Math.Max(1, history.Viewport.Height - 1));
            rendering = false;
            SelectResult();
            feedback.Text = result.ExcludedPostprocessors.Count == 0 ? "Прогон завершён." :
                "Исключённые обработчики реплик — " + string.Join(", ", result.ExcludedPostprocessors);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            if (!Detached) feedback.Text = "Прогон отменён.";
        }
        finally
        {
            cancellation = null;
            if (!Detached) UpdateControls();
        }
    }

    private async Task SaveAsync()
    {
        var result = SelectedResult();
        if (result is null || !save.Enabled) return;
        await Backend.SavePreviewAsync(result);
        baseline = await Backend.ConfigurationAsync();
        try
        {
            await Backend.ReloadAsync();
            feedback.Text = "Вариант сохранён и применён.";
        }
        catch (SonatryException error) when (error.Code == "host_busy")
        {
            feedback.Text = "Вариант сохранён. Примените настройки после завершения текущих записей и заданий.";
        }
        baseline = await Backend.ConfigurationAsync();
        UpdateControls();
        Context.Refresh();
    }

    private string? SelectedModule() => moduleIds.ElementAtOrDefault(modules.Value?.SelectedCell.Y ?? -1);
    private RecognitionPreviewResult? SelectedResult() => results.ElementAtOrDefault(history.Value?.SelectedCell.Y ?? -1);

    private void SelectResult()
    {
        if (rendering || SelectedResult() is not { } result) return;
        draft = ConfigurationStore.Snapshot(result.Options.Configuration);
        profileId = result.Options.ProfileId;
        original.Text = ResultText(results[0]);
        candidate.Text = ResultText(result);
        candidateFrame.Title = $"Вариант {results.IndexOf(result) + 1} · {result.ActualDurationSeconds:0.##} с · {result.ElapsedMilliseconds} мс";
        RenderModules();
    }

    private static string ResultText(RecognitionPreviewResult result)
    {
        var text = string.Join("\n\n", result.Transcript.Segments.Select(segment => $"[{TuiWidgets.Time(segment.Start)}] {segment.Text}"));
        if (result.Transcript.Session.Failure is { } failure) return failure.Message + "\n\n" + text;
        return text.Length == 0 ? "Речь не распознана." : text;
    }

    private void RenderModules()
    {
        if (draft is null) return;
        moduleIds = draft.Plugins.Keys.ToArray();
        TuiWidgets.SetRows(modules, ["Модуль", "Вкл", "Тип"], draft.Plugins.Select(item =>
            new[] { item.Key, item.Value.Enabled ? "Да" : "—", item.Value.Type }));
        UpdateControls();
    }

    private void ClearResults()
    {
        results.Clear();
        rendering = true;
        TuiWidgets.SetRows(history, ["№", "Время, мс", "Результат"], []);
        rendering = false;
        original.Text = "";
        candidate.Text = "";
    }

    private void UpdateControls()
    {
        var ready = draft is not null && cancellation is null;
        foreach (var button in editors) button.Enabled = ready;
        TuiWidgets.SetButtonText(toggle, SelectedModule() is { } id && draft?.Plugins[id].Enabled == true ? "Выкл" : "Вкл");
        run.Enabled = ready && path.Length > 0;
        cancel.Enabled = cancellation is not null;
        var result = SelectedResult();
        save.Enabled = ready && result?.Transcript.Session.State == SessionState.Completed &&
            ConfigurationStore.Revision(draft!) == result.ConfigurationRevision &&
            result.Options.BaseRevision == baseline?.Revision;
        modules.Enabled = ready;
        history.Enabled = ready;
        source.Text = path.Length == 0 ? "WAV не выбран" :
            $"{Path.GetFileName(path)} · {start:0.###}–{start + duration:0.###} с · {profileId}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) cancellation?.Cancel();
        base.Dispose(disposing);
    }
}

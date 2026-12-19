using System.Globalization;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Configuration;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiConfigurationPage : TuiPage
{
    private readonly TuiConfigurationSection section;
    private readonly TableView instances = TuiWidgets.Table("Экземпляр", "Состояние", "Тип");
    private readonly TableView parameters = TuiWidgets.Table("Параметр", "Значение");
    private readonly Label explanation = new() { X = 1, Y = Pos.AnchorEnd(3), Width = Dim.Fill(1), Height = 2 };
    private ConfigurationSnapshot? snapshot;
    private string[] ids = [];
    private IReadOnlyList<TuiField> fields = [];
    private readonly CheckBox enabled = new() { Text = "Включён" };
    private readonly Button apply;
    private readonly Button pluginIssues;
    private bool updatingControls;
    private string? Selected => ids.ElementAtOrDefault(instances.Value?.SelectedCell.Y ?? -1);

    public TuiConfigurationPage(TuiHostContext context, TuiConfigurationSection section) : base(context)
    {
        this.section = section;
        var left = TuiWidgets.Frame(section switch
        {
            TuiConfigurationSection.Plugins => "Модули обработки",
            TuiConfigurationSection.Profiles => "Профили",
            _ => "Настройки сервера"
        }, 2);
        left.Width = Dim.Percent(48); left.Height = Dim.Fill(3); left.Add(instances);
        var right = TuiWidgets.Frame("Параметры · Enter / двойной клик — изменить", 2);
        right.X = Pos.Right(left); right.Width = Dim.Fill(); right.Height = Dim.Fill(3); right.Add(parameters);
        Add(left, right, explanation);
        var add = TuiWidgets.Button("Добавить", () => Context.Perform(AddAsync));
        add.Visible = section != TuiConfigurationSection.Host;
        var edit = TuiWidgets.Button("Изменить", () => Context.Perform(EditAsync), Pos.Right(add));
        View toggle;
        if (section == TuiConfigurationSection.Plugins)
        {
            enabled.X = Pos.Right(edit); toggle = enabled;
            enabled.ValueChanged += (_, _) =>
            {
                if (updatingControls || Selected is not { } id) return;
                Context.Perform(async () =>
                {
                    try { await Backend.MutateAsync(new("enablePlugin", id, Enabled: enabled.Value == CheckState.Checked)); }
                    catch { RenderFields(); throw; }
                    await RefreshAsync();
                });
            };
        }
        else toggle = TuiWidgets.Button("По умолчанию", () => Context.Perform(UseProfileAsync), Pos.Right(edit));
        toggle.Visible = section != TuiConfigurationSection.Host;
        var remove = TuiWidgets.Button("Удалить", () => Context.Perform(RemoveAsync), Pos.Right(toggle) + 1);
        remove.Visible = section == TuiConfigurationSection.Plugins;
        var previous = section switch
        {
            TuiConfigurationSection.Plugins => remove,
            TuiConfigurationSection.Profiles => toggle,
            _ => edit
        };
        apply = TuiWidgets.Button("Применить", () => Context.Perform(() => TuiNotesActions.ReloadAsync(Context)), Pos.Right(previous), primary: true);
        apply.Enabled = false;
        pluginIssues = TuiWidgets.Button("Ошибки модулей", () =>
            TuiForms.Show(App!, "Ошибки модулей", string.Join("\n\n", snapshot?.PluginIssues ?? [])), Pos.Right(apply));
        pluginIssues.Visible = false;
        Add(add, edit, toggle, remove, apply, pluginIssues);
        instances.ValueChanged += (_, _) => RenderFields();
        parameters.Accepted += (_, _) => Context.Perform(EditAsync);
    }
    public override async Task RefreshAsync()
    {
        var current = await Backend.ConfigurationAsync();
        if (Detached) return;
        snapshot = current;
        var config = current.Configuration;
        var types = current.PluginTypes.Select(type => type.Type).ToHashSet(StringComparer.Ordinal);
        var rows = section switch
        {
            TuiConfigurationSection.Plugins => config.Plugins.Select(item => new[]
            {
                item.Key, item.Value.Enabled ? (types.Contains(item.Value.Type) ? "Включён" : "Недоступен") : "Отключён", item.Value.Type
            }).ToArray(),
            TuiConfigurationSection.Profiles => config.Profiles.Select(item => new[] { item.Key, item.Key == config.ActiveProfile ? "По умолчанию" : "", item.Value.RecognizerId }).ToArray(),
            _ => new[] { new[] { "Сервер", "", "Общие настройки" } }
        };
        ids = rows.Select(row => row[0]).ToArray();
        TuiWidgets.SetRows(instances, ["Экземпляр", "Состояние", "Тип"], rows);
        apply.Enabled = current.PendingReload;
        pluginIssues.Visible = section == TuiConfigurationSection.Plugins && current.PluginIssues.Count > 0;
        explanation.Text = current.PendingReload
            ? "Настройки сохранены. Нажмите «Применить» после завершения текущих записей и заданий."
            : "Выберите параметр справа и нажмите Enter.";
        RenderFields();
    }
    private void RenderFields()
    {
        if (snapshot is null) return;
        var id = Selected;
        var config = snapshot.Configuration;
        if (section == TuiConfigurationSection.Plugins)
        {
            updatingControls = true;
            var instance = id is not null ? config.Plugins[id] : null;
            enabled.Enabled = instance is not null && (instance.Enabled || snapshot.PluginTypes.Any(type => type.Type == instance.Type));
            enabled.Value = instance?.Enabled == true ? CheckState.Checked : CheckState.UnChecked;
            updatingControls = false;
        }
        fields = section switch
        {
            TuiConfigurationSection.Plugins when id is not null => PluginFields(config.Plugins[id]),
            TuiConfigurationSection.Profiles when id is not null => ProfileFields(config.Profiles[id]),
            TuiConfigurationSection.Host =>
            [
                new("activeProfile", "Профиль по умолчанию", config.ActiveProfile),
                new("archiveId", "Хранилище", config.ArchiveId),
                new("artifactStoreId", "Хранилище результатов", config.SelectedArtifactStoreId),
                new("analysisId", "Модуль итогов встречи", config.AnalysisId),
                new("fileSourceId", "Источник для аудиофайлов", config.FileSourceId),
                new("scopeId", "Рабочая область", config.ScopeId)
            ],
            _ => []
        };
        TuiWidgets.SetRows(parameters, ["Параметр", "Значение"], fields.Select(field =>
            new[] { field.Label, field.Id == "pipeline" ? "Enter — открыть конфигурацию графа" :
                field.Id == "postprocessors" && field.Value.Length == 0 ? "Выключены" : field.Value }));
    }

    private TuiField[] PluginFields(PluginInstance instance) => snapshot!.PluginTypes.FirstOrDefault(type => type.Type == instance.Type)?.Parameters
        .Select(parameter => new TuiField(parameter.Key, parameter.Description,
            instance.Settings.GetValueOrDefault(parameter.Key, parameter.Default), Parameter: parameter)).ToArray() ?? [];

    private static TuiField[] ProfileFields(SessionProfile profile) =>
    [
        new("recognizerId", "Распознавание речи", profile.RecognizerId),
        new("segmenterId", "Разбиение звука", profile.SegmenterId),
        new("language", "Язык распознавания", profile.Language),
        new("chunkSeconds", "Длина фрагмента, с", profile.ChunkSeconds.ToString(CultureInfo.InvariantCulture)),
        new("audioQueueCapacity", "Размер очереди аудио", profile.AudioQueueCapacity.ToString(CultureInfo.InvariantCulture)),
        new("postprocessors", "Обработчики реплик", string.Join(", ", profile.Postprocessors ?? [])),
        new("pipeline", "Граф обработки (JSON)", JsonSerializer.Serialize(profile.Pipeline, ConfigurationStore.JsonOptions), Multiline: true)
    ];

    private async Task AddAsync()
    {
        var addingPlugin = section == TuiConfigurationSection.Plugins;
        if (addingPlugin) await RefreshAsync();
        if (Detached || snapshot is null) return;
        var types = snapshot.PluginTypes.Where(type => type.Roles.Contains("host", StringComparer.Ordinal)).Select(type => type.Type).ToArray();
        if (addingPlugin && types.Length == 0) return;
        TuiField[] inputs = addingPlugin
            ? [new("id", "Имя экземпляра"), new("type", "Тип модуля", types[0], types)]
            : [new("id", "Имя нового профиля")];
        var values = TuiForms.Edit(App!, addingPlugin ? "Добавить модуль" : "Добавить профиль", inputs, "Добавить");
        if (values is null) return;
        await Backend.MutateAsync(new(addingPlugin ? "addPlugin" : "addProfile", values["id"], Type: values.GetValueOrDefault("type")));
        await RefreshAsync();
    }
    private async Task EditAsync()
    {
        if (snapshot is null || Selected is not { } id) return;
        var index = parameters.Value?.SelectedCell.Y ?? -1;
        if (index < 0 || index >= fields.Count) return;
        var field = fields[index];
        if (section == TuiConfigurationSection.Profiles && field.Id == "postprocessors")
        {
            await SelectPostprocessorsAsync(id);
            return;
        }
        var operation = section switch
        {
            TuiConfigurationSection.Plugins => "setPlugin",
            TuiConfigurationSection.Profiles => "setProfile",
            _ => "setHost"
        };
        var category = field.Parameter?.Kind is { } kind && kind.StartsWith("plugin:", StringComparison.Ordinal)
            ? kind[7..]
            : section == TuiConfigurationSection.Plugins ? null : field.Id switch
            {
                "recognizerId" => "recognizer", "segmenterId" => "segmenter", "archiveId" => "archive", "artifactStoreId" => "artifact-store",
                "analysisId" => "meeting-analyzer", "fileSourceId" => "audio-source", _ => null
            };
        if (category is not null)
        {
            var options = Instances(category);
            if (options.Length == 0)
            {
                TuiForms.Show(App!, field.Label, "Сначала включите подходящий модуль в разделе «Модули обработки».");
                return;
            }
            var selectedId = TuiForms.Choose(App!, field.Label, options, search: true, selected: field.Value);
            if (selectedId is null) return;
            await Backend.MutateAsync(new(operation, id, field.Id, selectedId));
        }
        else
        {
            var choices = field.Parameter?.Kind == "credential" ? ["", ..await Backend.CredentialsAsync()] : field.Choices;
            if (Detached) return;
            if (field.Id == "activeProfile") choices = snapshot.Configuration.Profiles.Keys.ToArray();
            var values = TuiForms.Edit(App!, field.Label, [field with { Choices = choices }]);
            if (values is null) return;
            await Backend.MutateAsync(new(operation, id, field.Id, values[field.Id]));
        }
        await RefreshAsync();
    }

    private async Task SelectPostprocessorsAsync(string profileId)
    {
        var current = snapshot!.Configuration.Profiles[profileId].Postprocessors ?? [];
        var available = Instances("segment-postprocessor").ToHashSet(StringComparer.Ordinal);
        var options = current.Concat(available).Distinct(StringComparer.Ordinal).ToArray();
        if (options.Length == 0)
        {
            TuiForms.Show(App!, "Обработчики реплик", "Включите нужные обработчики в разделе «Модули обработки».");
            return;
        }
        var labels = options.Select(id => available.Contains(id) ? id : id + " · недоступен").ToArray();
        var selected = TuiForms.ChooseMany(App!, "Обработчики реплик", labels, current.Distinct().Count(), maximum: 8);
        if (selected is null) return;
        await Backend.MutateAsync(new("setProfile", profileId, "postprocessors", string.Join(',', selected.Select(index => options[index]))));
        await RefreshAsync();
    }

    private string[] Instances(string category)
    {
        var types = snapshot!.PluginTypes.Where(type => type.ProvidesCapability(category)).Select(type => type.Type).ToHashSet();
        return snapshot.Configuration.Plugins.Where(item => item.Value.Enabled && types.Contains(item.Value.Type))
            .Select(item => item.Key).Order(StringComparer.Ordinal).ToArray();
    }
    private async Task UseProfileAsync()
    {
        if (snapshot is null || Selected is not { } id) return;
        await Backend.MutateAsync(new("setHost", Key: "activeProfile", Value: id));
        await RefreshAsync();
    }
    private async Task RemoveAsync()
    {
        if (Selected is not { } id || !TuiForms.Confirm(App!, "Удалить плагин", "Удалить экземпляр «" + id + "»?")) return;
        await Backend.MutateAsync(new("removePlugin", id));
        await RefreshAsync();
    }
}

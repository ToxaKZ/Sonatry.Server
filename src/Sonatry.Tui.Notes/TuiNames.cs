namespace Sonatry.Tui;

public static class TuiNames
{
    public static string Position(TimeSpan time) => time.TotalHours >= 1 ? TuiWidgets.Time(time) : $"{time.Minutes:00}:{time.Seconds:00}";
    public static string Duration(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours} ч {time.Minutes} мин" : time.TotalMinutes >= 1 ? $"{(int)time.TotalMinutes} мин {time.Seconds} с" : $"{time.Seconds} с";
    public static string Permission(AudioCapturePermission permission) => permission.State switch
    {
        "granted" => "Доступ разрешён", "notDetermined" => "При старте система попросит доступ",
        "denied" => "Разрешите доступ в настройках конфиденциальности", "restricted" => "Доступ ограничен системой",
        "unknown" => "Система проверит разрешение при запуске записи", _ => "Источник недоступен"
    };
    public static string Recent(SessionSnapshot meeting)
    {
        const string prefix = "Встреча ";
        return meeting.Title.StartsWith(prefix, StringComparison.Ordinal) && DateTime.TryParseExact(meeting.Title[prefix.Length..], "yyyy-MM-dd HH:mm",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var time)
            ? time.ToString("HH:mm") + " · Встреча" : TuiWidgets.Safe(meeting.Title);
    }
    public static string Track(string id) => id switch { "macos-microphone" => "Микрофон", "macos-system" => "Системный звук", "file" => "Аудиофайл", _ => TuiWidgets.Safe(id) };
    public static string State(SessionState state) => state switch
    {
        SessionState.Created => "Готово к записи", SessionState.Starting => "Подключаем звук…", SessionState.Running => "Идёт запись",
        SessionState.Stopping => "Завершаем запись…", SessionState.Completed => "Запись завершена", SessionState.Canceled => "Запись прервана",
        SessionState.Failed => "Ошибка записи", _ => "Запись прервана"
    };
}

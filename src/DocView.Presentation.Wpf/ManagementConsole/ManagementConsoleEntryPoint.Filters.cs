using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

public sealed partial class ManagementConsoleEntryPoint
{
    private ManagementFilterDraft? draft;
    private ManagementFilterSettings filterSettings = new();
    private int filterReturnScreen, filterSelection;
    private static readonly string[] ImportanceNames = ["Все уровни", "Ошибки и предупреждения", "Только ошибки"];
    private static readonly string[] SourceNames = ["Все источники", "SQL", "Компоненты"];
    private static readonly string[] StateNames = ["Все выполнения", "Выполняются сейчас", "Завершённые"];
    private static readonly string[] QuickNames = ["Свои условия", "Все события", "Все ошибки", "Ошибки и предупреждения", "Все SQL", "Ошибки SQL", "Предупреждения/ошибки SQL", "Медленные SQL"];
    private void OpenFilters() { filterReturnScreen = screen; draft = view.BeginDraft(); filterSelection = 0; screen = 8; }
    private string FilterSummary(ManagementFilters value)
    {
        var observedConnections = view.Connections().ToDictionary(x => x.Id, StringComparer.Ordinal);
        string selectors = value.ConnectionIds.IsEmpty ? "" : " · " + string.Join(" / ", value.ConnectionIds.Select(id =>
        {
            observedConnections.TryGetValue(id, out var item);
            return item is null ? "подключение " + id : $"{item.DatabaseKey}/{item.Server}/{item.Database}/{id[(id.IndexOf('/') + 1)..]}";
        }));
        string result = $"{QuickNames[(int)value.Quick]} · {SourceNames[(int)value.Source]} · {ImportanceNames[(int)value.Importance]} · {Presets[(int)value.Presentation]}";
        if (value.Source == ManagementSource.Components) result += $" · компонентов:{value.ComponentIds.Length} {value.ComponentContains}";
        return result + selectors + (value.DatabaseKeys.IsEmpty ? "" : " · " + string.Join("/", value.DatabaseKeys))
            + (value.DurationGreaterThan is { } ms ? $" · {(value.State == ManagementExecutionState.Active ? "Выполняется" : "Завершено")} > {ms.ToString(CultureInfo.CurrentCulture)} мс" : "")
            + (value.SqlText.Length == 0 ? "" : " · SQL содержит: " + value.SqlText)
            + (value.ConnectionSearch.Length == 0 ? "" : " · строка подключения содержит: " + value.ConnectionSearch)
            + (value.Search.Length == 0 ? "" : " · общий поиск: " + value.Search)
            + (value.OperationId is null ? "" : " · операция:" + value.OperationId)
            + (value.Since is null ? "" : $" · с {value.Since:O}") + (value.Until is null ? "" : $" · до {value.Until:O}")
            + (value.State == ManagementExecutionState.All ? "" : " · " + StateNames[(int)value.State]);
    }
    private void DrawFilters()
    {
        var value = draft!.Value;
        Write("ФИЛЬТРЫ · Черновик: Enter применить; Esc отменить; ↑↓ строки");
        Write("Быстро:1 все;2 ошибки;3 ошибки/предупр.");
        Write("4 SQL;5 SQL ошибки;6 SQL предупр.;7 медленные");
        Write("R сбросить черновик; N сохранить набор; M загрузить/удалить; F1..F4 формат");
        string[] fields = [
            "E Важность: " + ImportanceNames[(int)value.Importance],
            "S Источник: " + SourceNames[(int)value.Source],
            "C Компоненты (ИЛИ): " + (value.ComponentIds.IsEmpty ? "все" : string.Join(" / ", value.ComponentIds.Select(id => view.Components().FirstOrDefault(x => x.Id == id).Name ?? id))),
            "K Подключения (ИЛИ): " + (value.ConnectionIds.IsEmpty ? "все" : string.Join(" / ", value.ConnectionIds)),
            "D Ключи DS (ИЛИ): " + (value.DatabaseKeys.IsEmpty ? "все" : string.Join(" / ", value.DatabaseKeys)),
            "T Дольше, мс (строго >): " + (value.DurationGreaterThan?.ToString(CultureInfo.CurrentCulture) ?? "выключено"),
            "Q SQL / объект содержит: " + value.SqlText,
            "B Строка подключения содержит: " + value.ConnectionSearch,
            "A Состояние: " + StateNames[(int)value.State],
            "G Общий поиск: " + value.Search,
            "O OperationId: " + value.OperationId,
            "I События с: " + value.Since?.ToString("O"),
            "Y События до: " + value.Until?.ToString("O"),
            "F1..F4 Представление: " + Presets[(int)value.Presentation]
        ];
        filterSelection = Math.Clamp(filterSelection, 0, fields.Length - 1);
        int height = Math.Max(1, SafeHeight() - (drawing?.Count ?? 6) - 3);
        int first = Math.Clamp(filterSelection - height / 2, 0, Math.Max(0, fields.Length - height));
        foreach (var item in fields.Select((text, index) => (text, index)).Skip(first).Take(height))
            Write((item.index == filterSelection ? "> " : "  ") + item.text);
        Write($"Строка {filterSelection + 1}/{fields.Length}. Условия И; внутри списка ИЛИ. Поиски только в сеансе.");
        Write("SQL-время клиентское; пусто выключает условие. Файл собирает все уровни.");
    }
    private async Task HandleFiltersAsync(ConsoleKeyInfo key, CancellationToken token)
    {
        if (key.Key == ConsoleKey.Escape) { draft = null; screen = filterReturnScreen; notice = "Черновик фильтров отменён."; return; }
        if (key.Key == ConsoleKey.Enter)
        { try { draft!.Commit(view); SaveSettings(); draft = null; screen = filterReturnScreen; notice = "Фильтры применены целиком; поиски остаются в сеансе."; } catch (ArgumentException) { notice = "Некорректные условия: действующий фильтр не изменён."; } return; }
        if (key.Key == ConsoleKey.UpArrow) { filterSelection = Math.Max(0, filterSelection - 1); return; }
        if (key.Key == ConsoleKey.DownArrow) { filterSelection = Math.Min(13, filterSelection + 1); return; }
        if (key.KeyChar is >= '1' and <= '7')
        {
            var quick = (ManagementQuickFilter)(key.KeyChar - '0'); double? threshold = null;
            if (quick == ManagementQuickFilter.SlowSql)
            {
                string input = await PromptAsync($"Порог клиентского времени, мс (последний {view.LastSlowThreshold.ToString(CultureInfo.CurrentCulture)}; пусто оставить):", false, token);
                if (promptCancelled) return;
                if (!ManagementFilters.TryDuration(input, out threshold)) { notice = "Нужно конечное число >=0; набор не изменён."; return; }
            }
            view.ApplyQuick(quick, threshold); draft = view.BeginDraft(); SaveSettings(); notice = "Сразу применён набор: " + QuickNames[(int)quick]; return;
        }
        if (key.Key == ConsoleKey.N)
        {
            string name = await PromptAsync("Имя набора (до80; имя хранится открыто, без поисковых строк):", false, token);
            if (promptCancelled) return;
            try { filterSettings = filterSettings.SaveNamed(name, draft!.Value); SaveSettings(); notice = "Сохранены selectors/порог/уровни/время; SQL, общий и connection поиск не сохранены."; }
            catch (ArgumentException) { notice = "Имя1..80 без control, не более16 наборов."; } return;
        }
        if (key.Key == ConsoleKey.M) { await NamedFiltersAsync(token); return; }
        var value = draft!.Value;
        if (key.Key is >= ConsoleKey.F1 and <= ConsoleKey.F4) value = value with { Presentation = (ManagementPreset)(key.Key - ConsoleKey.F1) };
        else if (key.Key == ConsoleKey.F5) value = value.SelectSource(ManagementSource.Sql);
        else if (key.Key == ConsoleKey.R) value = new() { Presentation = value.Presentation };
        else if (key.Key == ConsoleKey.E) value = value with { Importance = (ManagementImportance)(((int)value.Importance + 1) % 3) };
        else if (key.Key == ConsoleKey.S) value = value.SelectSource((ManagementSource)(((int)value.Source + 1) % 3));
        else if (key.Key == ConsoleKey.A) value = value with { State = (ManagementExecutionState)(((int)value.State + 1) % 3) };
        else if (key.Key is ConsoleKey.C or ConsoleKey.K or ConsoleKey.D)
        {
            var choices = key.Key == ConsoleKey.C ? view.Components().Select(x => (x.Id, x.Name, Raw: "")).ToArray()
                : key.Key == ConsoleKey.K ? view.Connections().Select(x => (x.Id, Name: $"{x.DatabaseKey} / {x.Server} / {x.Database} / {x.Status} / {x.Id}", x.Raw)).ToArray()
                : new[] { "DS_doc", "DS_user", "DS_person", "DS_buh" }.Select(x => (Id: x, Name: x, Raw: "")).ToArray();
            var selected = await ChooseSelectorsAsync(choices, key.Key == ConsoleKey.C ? value.ComponentIds : key.Key == ConsoleKey.K ? value.ConnectionIds : value.DatabaseKeys, token);
            if (selected is null) return;
            value = key.Key == ConsoleKey.C ? value.SelectSource(ManagementSource.Components) with { ComponentIds = selected.Value }
                : key.Key == ConsoleKey.K ? value with { ConnectionIds = selected.Value } : value with { DatabaseKeys = selected.Value };
        }
        else if (key.Key is ConsoleKey.Q or ConsoleKey.B or ConsoleKey.G)
        {
            string query = await PromptAsync(key.Key == ConsoleKey.Q ? "SQL / процедура / функция в batch содержит (plain text):"
                : key.Key == ConsoleKey.B ? "Фактическая строка подключения содержит (plain text):" : "Общий поиск по событию:", false, token);
            if (promptCancelled) return;
            value = key.Key == ConsoleKey.Q ? value with { SqlText = query } : key.Key == ConsoleKey.B ? value with { ConnectionSearch = query } : value with { Search = query };
        }
        else if (key.Key == ConsoleKey.T)
        {
            string input = await PromptAsync("Клиентское выполнение дольше ... мс (пусто выключить; >=0):", false, token);
            if (promptCancelled) return;
            if (!ManagementFilters.TryDuration(input, out double? duration)) { notice = "Некорректное время: действующий фильтр и черновик не изменены."; return; }
            value = value with { DurationGreaterThan = duration, State = duration is not null && value.State == ManagementExecutionState.All ? ManagementExecutionState.Completed : value.State };
        }
        else if (key.Key == ConsoleKey.O)
        {
            string input = await PromptAsync("OperationId (пусто выключить):", false, token); if (promptCancelled) return;
            if (input.Length > 0 && !Guid.TryParse(input, out _)) { notice = "Нужен GUID; черновик не изменён."; return; }
            value = value with { OperationId = input.Length == 0 ? null : Guid.Parse(input) };
        }
        else if (key.Key == ConsoleKey.I)
        {
            string input = await PromptAsync("Последние минуты (пусто весь буфер; >0):", false, token); if (promptCancelled) return;
            if (!ManagementFilters.TryDuration(input, out double? minutes) || minutes is <= 0 or > 525600) { notice = "Нужно число минут >0, <=525600."; return; }
            value = value with { Since = minutes is null ? null : DateTimeOffset.UtcNow.AddMinutes(-minutes.Value) };
        }
        else if (key.Key == ConsoleKey.Y)
        {
            string input = await PromptAsync("До времени ISO8601 (пусто выключить):", false, token); if (promptCancelled) return;
            if (input.Length > 0 && !DateTimeOffset.TryParse(input, CultureInfo.CurrentCulture, DateTimeStyles.None, out _)) { notice = "Нужно корректное время ISO8601."; return; }
            value = value with { Until = input.Length == 0 ? null : DateTimeOffset.Parse(input, CultureInfo.CurrentCulture) };
        }
        else return;
        try { draft.Value = (value with { Quick = ManagementQuickFilter.Custom }).Validate(); notice = "Черновик изменён. Enter — применить; Esc — отменить."; }
        catch (ArgumentException) { notice = "Некорректное пересечение времени/условий; черновик не изменён."; }
    }
    private async Task<ImmutableArray<string>?> ChooseSelectorsAsync((string Id, string Name, string Raw)[] choices, ImmutableArray<string> initial, CancellationToken token)
    {
        var chosen = initial.ToHashSet(StringComparer.Ordinal); int index = 0;
        while (true)
        {
            Write("Выбор: ↑↓, Space отметить (ИЛИ), R все, V raw детали; Enter принять, Esc отменить.");
            int height = Math.Max(1, SafeHeight() - 6), first = Math.Max(0, index - height / 2);
            foreach (var row in choices.Select((item, i) => (item, i)).Skip(first).Take(height))
                Write($"{(row.i == index ? ">" : " ")}[{(chosen.Contains(row.item.Id) ? "x" : " ")}] {row.item.Name}");
            if (choices.Length == 0) Write("Подключения/компоненты ещё не наблюдались. БД не опрашивается.");
            var key = await ReadKeyAsync(token);
            if (key.Key == ConsoleKey.Escape) return null;
            if (key.Key == ConsoleKey.Enter) { if (chosen.Count <= 128) return chosen.Order(StringComparer.Ordinal).ToImmutableArray(); Write("Максимум128 selectors."); }
            if (key.Key == ConsoleKey.UpArrow) index = Math.Max(0, index - 1);
            if (key.Key == ConsoleKey.DownArrow) index = Math.Min(Math.Max(0, choices.Length - 1), index + 1);
            if (key.Key == ConsoleKey.R) chosen.Clear();
            if (choices.Length > 0 && key.Key == ConsoleKey.Spacebar) { if (!chosen.Remove(choices[index].Id)) chosen.Add(choices[index].Id); }
            if (choices.Length > 0 && key.Key == ConsoleKey.V) { WriteDetail(choices[index].Raw.Length == 0 ? "Raw не передан/защищённый readback; восстановления нет." : choices[index].Raw); await ReadKeyAsync(token); }
        }
    }
    private async Task NamedFiltersAsync(CancellationToken token)
    {
        int index = 0;
        while (true)
        {
            Write("Наборы: ↑↓ Enter применить сразу; Delete удалить; Esc назад. Поиски не восстанавливаются.");
            var named = filterSettings.Named; int first = Math.Max(0, index - Math.Max(1, SafeHeight() - 5) / 2);
            foreach (var item in named.Select((value, i) => (value, i)).Skip(first).Take(Math.Max(1, SafeHeight() - 5))) Write((item.i == index ? "> " : "  ") + item.value.Name);
            if (named.Length == 0) Write("Сохранённых наборов нет. N сохраняет безопасные условия.");
            var key = await ReadKeyAsync(token); if (key.Key == ConsoleKey.Escape) return;
            if (key.Key == ConsoleKey.UpArrow) index = Math.Max(0, index - 1);
            if (key.Key == ConsoleKey.DownArrow) index = Math.Min(Math.Max(0, named.Length - 1), index + 1);
            if (named.Length > 0 && key.Key == ConsoleKey.Delete) { filterSettings = filterSettings with { Named = named.RemoveAt(index) }; index = Math.Min(index, Math.Max(0, named.Length - 2)); SaveSettings(); }
            if (named.Length > 0 && key.Key == ConsoleKey.Enter) { view.Apply(named[index].Conditions); draft = view.BeginDraft(); SaveSettings(); notice = "Восстановлены безопасные условия; поисковые строки не сохранены."; return; }
        }
    }
    private void ApplyInitialDisplayLevel()
    {
        if (initialDisplayLevel is null) return;
        view.MinimumLevel = initialDisplayLevel;
        if (initialDisplayLevel is "Trace" or "Verbose") view.Preset = ManagementPreset.All;
        else if (initialDisplayLevel == "Debug") view.Preset = ManagementPreset.Detailed;
        notice = "CLI display-level применён к важности/представлению; файл остаётся полным.";
    }
    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath) || new FileInfo(SettingsPath).Length > ManagementFilterSettings.MaximumBytes) return;
            filterSettings = ManagementFilterSettings.Read(File.ReadAllText(SettingsPath), out bool migrated);
            view.Apply(filterSettings.Last); view.LastSlowThreshold = filterSettings.LastSlowThreshold;
            notice = (migrated ? "Старые настройки перенесены. " : "Настройки восстановлены. ") + "Безопасные selectors/порог/уровни/время; поиски не сохранялись.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException) { notice = "Настройки консоли не загружены; defaults."; filterSettings = new(); }
    }
    private void SaveSettings()
    {
        string? temporary = null;
        try
        {
            filterSettings = (filterSettings with { Last = view.Filters, LastSlowThreshold = view.LastSlowThreshold }).Sanitize();
            string json = JsonSerializer.Serialize(filterSettings); if (Encoding.UTF8.GetByteCount(json) > ManagementFilterSettings.MaximumBytes) throw new ArgumentException("ConsoleSettingsSizeLimit");
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!); temporary = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temporary, json, new UTF8Encoding(false)); File.Move(temporary, SettingsPath, true); temporary = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { notice = "Безопасные настройки консоли не сохранены."; }
        finally { if (temporary is not null) try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}

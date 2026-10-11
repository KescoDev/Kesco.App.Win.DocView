using System.IO;
using System.Text;
using System.Text.Json;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Auxiliary terminal mode. Construction creates no WPF window, SQL connection or business runtime.</summary>
public sealed class ManagementConsoleEntryPoint(string logDirectory, IManagementConnectionEditor connections,
    string? isolatedTestNamespace = null, Action<string>? interactionObserver = null) : IManagementConsoleEntryPoint
{
    private readonly ManagementView view = new();
    private readonly OperationStatistics statistics = new();
    private readonly ManagementDiagnosticClient client = new(isolatedTestNamespace);
    private ResidentSnapshot? resident;
    private long after, gap;
    private int screen, selection, scroll;
    private int connectionSelection;
    private long? selectedSequence;
    private bool online, exit;
    private bool providerBacklog;
    private bool promptCancelled;
    private string? drawnMenu;
    private string notice = "";
    private DateTimeOffset nextRefresh;
    private readonly ManagementScreenBuffer screenBuffer = new();
    private List<string>? drawing;
    private static readonly string[] Menu = ["Состояние", "Логи", "Операции Torch", "Подключения к БД", "Настройки отображения", "Сохранить отчёт", "Выход"];
    private static readonly string[] Presets = ["Кратко", "Обычно", "Подробно", "Всё", "Только SQL-команды"];
    private string SettingsPath => isolatedTestNamespace is not null
        ? Path.Combine(logDirectory, "console-observer.json")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kesco", "DocView", "console.json");
    /// <inheritdoc />
    public async Task<int> RunAsync(CancellationToken token = default)
    {
        using var terminal = new ManagementTerminalSession(dedicatedWindow: true);
        using var owned = CancellationTokenSource.CreateLinkedTokenSource(token);
        ConsoleCancelEventHandler cancel = (_, args) => { args.Cancel = true; owned.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            Console.OutputEncoding = Encoding.UTF8; LoadSettings();
            await RefreshAsync(owned.Token);
            if (Console.IsInputRedirected || Console.IsOutputRedirected)
            { WriteStatus(); Write("Неинтерактивный режим: конечный безопасный snapshot; SQL не выполняется."); return 0; }
            while (!exit && !owned.IsCancellationRequested)
            {
                if (DateTimeOffset.UtcNow >= nextRefresh) await RefreshAsync(owned.Token);
                Draw();
                while (!Console.KeyAvailable && !owned.IsCancellationRequested && DateTimeOffset.UtcNow < nextRefresh)
                    await Task.Delay(50, owned.Token);
                if (owned.IsCancellationRequested) break;
                if (!Console.KeyAvailable) continue;
                await HandleAsync(NavigationKey(Console.ReadKey(intercept: true)), owned.Token);
            }
            SaveSettings(); return 0;
        }
        catch (OperationCanceledException) when (owned.IsCancellationRequested) { return 0; }
        catch (IOException) { return 2; }
        finally { Console.CancelKeyPress -= cancel; }
    }
    private async Task RefreshAsync(CancellationToken token)
    {
        try
        {
            var response = await client.ReadAsync(after, token); resident = response.Snapshot; online = true; gap += response.Gap;
            view.Add(response.Events); if (response.Events.Length > 0) after = response.Events[^1].Sequence;
            providerBacklog = response.Latest > after;
            foreach (var item in response.Events.Where(x => x.EventId == 3100))
                if (Guid.TryParse(ManagementView.Field(item, "OperationId"), out var id) &&
                    Enum.TryParse<OperationOutcome>(ManagementView.Field(item, "Outcome"), out var outcome) &&
                    double.TryParse(ManagementView.Field(item, "ElapsedMs"), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double ms))
                    statistics.Add(new(id, null, item.Operation, ManagementView.Field(item, "Stage"), outcome, TimeSpan.FromMilliseconds(ms)));
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or UnauthorizedAccessException or JsonException)
        { if (token.IsCancellationRequested) throw; online = false; providerBacklog = false; notice = "Основной экземпляр недоступен: офлайн. Его операции не отменены."; }
        // Drain a backlog promptly in bounded pages; idle sampling remains once per second.
        nextRefresh = DateTimeOffset.UtcNow.AddMilliseconds(online && resident is not null && providerBacklog ? 50 : 1000);
    }
    private void Draw()
    {
        drawing = [];
        try
        {
            DrawContents();
            if (drawing.Count == 0) return;
            int width = Math.Max(1, Console.WindowWidth - 1), height = Math.Max(1, Console.WindowHeight - 1);
            bool cursor = Console.CursorVisible;
            try
            {
                Console.CursorVisible = false;
                foreach (var row in screenBuffer.Update(drawing, width, height))
                {
                    Console.SetCursorPosition(Console.WindowLeft, Console.WindowTop + row.Row);
                    Console.Write(row.Text);
                }
                Console.SetCursorPosition(Console.WindowLeft, Console.WindowTop + Math.Min(drawing.Count, height - 1));
            }
            finally { Console.CursorVisible = cursor; }
        }
        catch (Exception error) when (error is IOException or ArgumentOutOfRangeException) { screenBuffer.Invalidate(); }
        finally { drawing = null; }
    }
    private void DrawContents()
    {
        if (screen == 0)
        {
            string signature = $"{selection}|{online}|{view.Preset}|{notice}|{view.Paused}|{SafeHeight()}|{SafeWidth()}";
            if (drawnMenu == signature) return;
            drawnMenu = signature;
        }
        else drawnMenu = null;
        Write($"DocView — обслуживание | {(online ? "подключён" : "офлайн")} | {Presets[(int)view.Preset]}{(view.Paused ? " | ПАУЗА ЭКРАНА" : "")}");
        Write(notice);
        if (screen == 0)
        { for (int i = 0; i < Menu.Length; i++) Write($"{(i == selection ? ">" : " ")} {(i == 6 ? 0 : i + 1)}. {Menu[i]}"); Write("↑↓ Enter / цифры; Esc — запрос выхода."); return; }
        Write("Esc — назад; F1..F5 — пресет; P — пауза; / — поиск; R — сброс; L — к последним.");
        if (screen == 1) WriteStatus();
        else if (screen == 2)
        {
            var rows = view.Rows();
            if (selectedSequence is { } anchor && Array.FindIndex(rows, x => x.Sequence == anchor) is >= 0 and var index)
                scroll = rows.Length - index - 1;
            int height = Math.Max(3, SafeHeight() - 9);
            int start = Math.Max(0, rows.Length - height - scroll);
            foreach (var item in rows.Skip(start).Take(height)) Write((item == rows.Reverse().Skip(scroll).FirstOrDefault() ? "> " : "  ") + FormatRow(item));
            Write($"Собрано {view.Count}, показано {rows.Length}, скрыто/свёрнуто {view.Count - rows.Length}; observer gap {gap}, retired {view.Retired}.");
            WriteDetail($"Filters: search={view.Search}; DS={view.DatabaseKey}; component={view.Component}; operation={view.OperationId}; since={view.Since:O}; level={view.MinimumLevel}; errors={view.ErrorsOnly}; active={view.ActiveOnly}; duration={view.MinimumDuration}");
            Write("Enter — detail; S — saved; E — errors; A — active; D — DS; T — duration; C — component; O — OperationId; I — interval; V — level.");
        }
        else if (screen == 3)
        {
            if (resident?.ActiveOperationsTruncated == true) Write($"Active operations: {resident.ActiveOperationCount}; first {resident.ActiveOperations.Count} displayed (bounded snapshot).");
            foreach (var item in resident?.ActiveOperations ?? []) Write($"{item.OperationId} {item.Operation}: {item.Stage}, {item.Elapsed.TotalMilliseconds:F0} мс (последний измеренный этап)");
            foreach (var row in statistics.Read()) Write($"{row.Operation}: n={row.Count}, mean={row.MeanMs:F1}, max={row.MaxMs:F1}, p95={row.P95Ms:F1} мс");
            foreach (var row in statistics.Outcomes()) Write($"{row.Operation}: success={row.Success}, error={row.Error}, cancelled={row.Cancelled}, timeout={row.Timeout}");
            Write($"Observer interval: {statistics.Interval.TotalMinutes:F0} minutes; I — change interval.");
            Write("R сбрасывает только статистику этого наблюдателя. Неизмеренные стадии отсутствуют, не нулевые.");
        }
        else if (screen == 4) Write("1 DS_user; 2 DS_doc; 3 DS_person; 4 DS_buh. Enter/цифра — явный редактор выбранного ключа.");
        else if (screen == 5) Write("F1 Кратко; F2 Обычно; F3 Подробно; F4 Всё; F5 Только SQL-команды. Файл всегда Trace..Critical. E — переменная процесса WPF.");
    }
    private void WriteStatus()
    {
        Write($"Связь: {(online ? "online" : "offline")}");
        if (resident is not { } value) { Write("Resident metrics unavailable; SQL не проверялся."); return; }
        Write($"Версия {value.Version}; PID {value.ProcessId}; start {value.StartTime:O}; uptime {value.Uptime}");
        Write($"Память {value.WorkingSetBytes / 1048576} МБ; CPU (накоплено) {value.CpuTime}; UI heartbeat age {value.UiHeartbeatAge?.ToString() ?? "не измерен"}");
        Write($"Workers {value.Workers?.ToString() ?? "не измерено"}; queue {value.QueuedWork?.ToString() ?? "не измерено"}; channel response {value.CapturedAt:O}");
        Write($"Collector: file dropped={value.Collector.FileDropped}, failures={value.Collector.WriteFailures}, observer retired={value.Collector.ObserverDropped}, drain timeout={value.Collector.ShutdownTimedOut}");
        if (value.Collector.FileDropped != 0 || value.Collector.WriteFailures != 0 || value.Collector.ShutdownTimedOut) Write("DEGRADED: журнал нельзя считать полным.");
    }
    private async Task HandleAsync(ConsoleKeyInfo key, CancellationToken token)
    {
        // Optional bounded fixture observer contains navigation keys only, never draft/search input.
        try { interactionObserver?.Invoke($"Screen={screen};Key={key.Key};Preset={view.Preset}"); } catch { }
        if (key.Key >= ConsoleKey.F1 && key.Key <= ConsoleKey.F5) { view.Preset = (ManagementPreset)(key.Key - ConsoleKey.F1); SaveSettings(); return; }
        if (key.Key == ConsoleKey.Escape)
        { if (screen != 0) { screen = 0; return; } Write("Выйти только из консоли? Y/N"); exit = (await ReadKeyAsync(token)).Key == ConsoleKey.Y; return; }
        if (screen == 0)
        {
            if (key.Key == ConsoleKey.UpArrow) selection = (selection + 6) % 7;
            else if (key.Key == ConsoleKey.DownArrow) selection = (selection + 1) % 7;
            else if (key.Key == ConsoleKey.Enter || key.KeyChar is >= '0' and <= '6')
            {
                int choice = key.Key == ConsoleKey.Enter ? (selection == 6 ? 0 : selection + 1) : key.KeyChar - '0';
                if (choice == 0) { Write("Выйти только из консоли? Y/N"); exit = (await ReadKeyAsync(token)).Key == ConsoleKey.Y; }
                else if (choice == 6) await ExportAsync(token); else screen = choice;
            }
            return;
        }
        if (screen == 5 && key.Key == ConsoleKey.E) { await EditEnvironmentAsync(token); return; }
        if (key.Key == ConsoleKey.P) view.TogglePause();
        else if (screen == 3 && key.Key == ConsoleKey.I)
        { if (double.TryParse(await PromptAsync("Statistics interval, minutes (1..1440):", false, token), out var value) && value is >= 1 and <= 1440) statistics.Interval = TimeSpan.FromMinutes(value); }
        else if (key.Key == ConsoleKey.R) { if (screen == 3) statistics.Reset(); else view.ResetFilters(); }
        else if (key.KeyChar == '/') { view.Search = await PromptAsync("Поиск (plain text):", false, token); SaveSettings(); }
        else if (screen == 2)
        {
            if (key.Key == ConsoleKey.UpArrow) SelectRow(-1);
            else if (key.Key == ConsoleKey.DownArrow) SelectRow(1);
            else if (key.Key == ConsoleKey.L) { scroll = 0; selectedSequence = null; }
            else if (key.Key == ConsoleKey.E) view.ErrorsOnly = !view.ErrorsOnly;
            else if (key.Key == ConsoleKey.A) view.ActiveOnly = !view.ActiveOnly;
            else if (key.Key == ConsoleKey.D) view.DatabaseKey = await PromptAsync("DS_* (пусто — все):", false, token);
            else if (key.Key == ConsoleKey.C) view.Component = await PromptAsync("Компонент (пусто — все):", false, token);
            else if (key.Key == ConsoleKey.O) view.OperationId = Guid.TryParse(await PromptAsync("OperationId (пусто — все):", false, token), out var operationId) ? operationId : null;
            else if (key.Key == ConsoleKey.I) view.Since = double.TryParse(await PromptAsync("Последние минуты (пусто — весь буфер):", false, token), out var minutes) && minutes is > 0 and < 525600 ? DateTimeOffset.UtcNow.AddMinutes(-minutes) : null;
            else if (key.Key == ConsoleKey.V)
            { var level = await PromptAsync("Verbose / Debug / Information / Warning / Error / Fatal:", false, token); view.MinimumLevel = new[] { "Verbose", "Debug", "Information", "Warning", "Error", "Fatal" }.FirstOrDefault(x => x.Equals(level, StringComparison.OrdinalIgnoreCase)) ?? "Verbose"; }
            else if (key.Key == ConsoleKey.T) view.MinimumDuration = double.TryParse(await PromptAsync("Длительность больше, мс:", false, token), out var ms) && double.IsFinite(ms) && ms >= 0 ? ms : null;
            else if (key.Key == ConsoleKey.S) { view.Add(ReadSaved(token)); notice = "Сохранённые безопасные события загружены (bounded readback)."; }
            else if (key.Key == ConsoleKey.Enter && view.Rows().Reverse().Skip(scroll).FirstOrDefault() is { } item)
            { WriteDetail(item.Message); foreach (var field in item.Properties) WriteDetail(field.Key + ": " + field.Value); if (ManagementView.Field(item, "TechnicalTruncation") == "True") WriteDetail("TECHNICALLY TRUNCATED: bounded producer capture; omitted suffix was not captured."); foreach (var related in view.Related(item.OperationId)) WriteDetail("RELATED " + FormatRow(related)); Write("Любая клавиша — назад"); await ReadKeyAsync(token); }
        }
        else if (screen == 4)
        {
            if (key.Key == ConsoleKey.UpArrow) connectionSelection = (connectionSelection + 3) % 4;
            else if (key.Key == ConsoleKey.DownArrow) connectionSelection = (connectionSelection + 1) % 4;
            else if (key.Key == ConsoleKey.Enter || key.KeyChar is >= '1' and <= '4')
            {
                if (key.Key != ConsoleKey.Enter) connectionSelection = key.KeyChar - '1';
                await EditConnectionAsync(new[] { "DS_user", "DS_doc", "DS_person", "DS_buh" }[connectionSelection], token);
            }
            notice = "Выбрано: " + new[] { "DS_user", "DS_doc", "DS_person", "DS_buh" }[connectionSelection];
        }
    }
    private async Task EditEnvironmentAsync(CancellationToken token)
    {
        string key = await PromptAsync("Имя переменной работающего DocView:", false, token);
        if (promptCancelled || string.IsNullOrWhiteSpace(key)) return;
        try
        {
            var response = await client.ReadEnvironmentAsync(key, token);
            if (response.Environment is not { Code: "Read" } setting) { notice = response.Environment?.Code ?? "ResidentEnvironmentNotSupported"; return; }
            WriteDetail($"PID {response.Snapshot.ProcessId}; {key}={setting.Value ?? "[ABSENT]"}");
            Write("C — изменить; D — удалить; Esc — назад; остальные клавиши — только просмотр.");
            var action = await ReadKeyAsync(token);
            if (action.Key is not (ConsoleKey.C or ConsoleKey.D)) return;
            string? value = action.Key == ConsoleKey.D ? null : await PromptAsync("Новое значение (только процесс DocView):", false, token);
            if (promptCancelled) return;
            WriteDetail($"{key}: {setting.Value ?? "[ABSENT]"} -> {value ?? "[DELETE]"}");
            Write("Изменить только переменную работающего DocView? Y/N. Реестр/system/user environment не меняются. Сервисы/БД не перезапускаются.");
            if ((await ReadKeyAsync(token)).Key != ConsoleKey.Y) return;
            var saved = await client.EditEnvironmentAsync(new(key, setting.Value, value), token);
            notice = saved.Environment?.Code ?? "ResidentEnvironmentNotSupported";
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or UnauthorizedAccessException or JsonException)
        { if (token.IsCancellationRequested) throw; notice = "Resident environment unavailable; reload and inspect before repeating any edit."; }
    }
    private void SelectRow(int direction)
    {
        var rows = view.Rows(); if (rows.Length == 0) return;
        int index = selectedSequence is { } anchor ? Array.FindIndex(rows, x => x.Sequence == anchor) : rows.Length - 1 - scroll;
        index = Math.Clamp(index + direction, 0, rows.Length - 1); selectedSequence = rows[index].Sequence; scroll = rows.Length - index - 1;
    }
    private async Task EditConnectionAsync(string key, CancellationToken token)
    {
        IConnectionDraft draft;
        try { draft = connections.Open(key); }
        catch { notice = "Источник недоступен; значение не прочитано и не изменено."; return; }
        while (true)
        {
            Write($"{key}: источник {draft.Summary.Source}; сервер {draft.Summary.Server}; БД {draft.Summary.Database}; auth {draft.Summary.Authentication}; issue {draft.Summary.Issue}");
            foreach (var item in draft.DisplayFields) Write(item.Key + "=" + item.Value);
            Write("F — поле; C — полная строка; T — явный test; S — validate/diff/save; Esc — назад.");
            var action = await ReadKeyAsync(token);
            if (action.Key == ConsoleKey.Escape)
            {
                if (!draft.Changed) return;
                Write("Черновик: S сохранить / D отбросить / любая другая остаться"); action = await ReadKeyAsync(token);
                if (action.Key == ConsoleKey.D) return;
                if (action.Key != ConsoleKey.S) continue;
            }
            if (action.Key == ConsoleKey.F)
            {
                var name = await PromptAsync("Поле:", false, token); if (promptCancelled) continue;
                var value = await PromptAsync("Значение:", false, token); if (promptCancelled) continue;
                Write(draft.SetField(name, value).Code);
            }
            else if (action.Key == ConsoleKey.C)
            { var value = await PromptAsync("Строка подключения:", false, token); if (!promptCancelled) Write(draft.SetConnectionString(value).Code); }
            else if (action.Key == ConsoleKey.T) Write((await draft.TestAsync(token)).Code);
            else if (action.Key == ConsoleKey.S)
            {
                var valid = draft.Validate(); Write(valid.Code); if (!valid.Success) continue;
                foreach (var difference in draft.Differences) Write(difference);
                Write($"Изменён только {key}; HKCU SOFTWARE\\Kesco — общий scope Kesco. Environment не меняется. Применение после перезапуска. Подтвердить Save? Y/N");
                if ((await ReadKeyAsync(token)).Key == ConsoleKey.Y) Write(draft.Save().Code);
            }
        }
    }
    private async Task ExportAsync(CancellationToken token)
    {
        try
        {
            string? path = await ManagementReportFilePicker.SelectAsync(token);
            if (string.IsNullOrWhiteSpace(path)) return;
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new { resident, Events = view.Rows().Select(ManagementSafeExport.Protect), gap,
                Statistics = statistics.Read().Select(x => new { x.Operation, x.Count, x.MeanMs, x.MaxMs, x.P95Ms }),
                Outcomes = statistics.Outcomes().Select(x => new { x.Operation, x.Success, x.Error, x.Cancelled, x.Timeout }) }, new JsonSerializerOptions { WriteIndented = true }), token);
            notice = "Безопасный snapshot сохранён.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception) { notice = "Не удалось сохранить отчёт."; }
    }
    private IEnumerable<ManagementEvent> ReadSaved(CancellationToken token)
    {
        if (!Directory.Exists(logDirectory)) yield break;
        int count = 0;
        foreach (var line in BoundedDiagnosticReadback.Read(logDirectory, token))
        {
            if (count >= 4096) yield break;
                ManagementEvent? item = null;
                try
                {
                    using var json = JsonDocument.Parse(line); var root = json.RootElement;
                    var fields = root.GetProperty("Properties").EnumerateObject().ToDictionary(x => x.Name, x => x.Value.ToString());
                    int id = 0;
                    if (root.GetProperty("Properties").TryGetProperty("EventId", out var eventId) && eventId.ValueKind == JsonValueKind.Object && eventId.TryGetProperty("Id", out var number)) id = number.GetInt32();
                    item = new(++count, root.GetProperty("Timestamp").GetDateTimeOffset(), root.GetProperty("Level").GetString() ?? "", id,
                        fields.GetValueOrDefault("SourceContext", ""), fields.GetValueOrDefault("Operation", ""),
                        Guid.TryParse(fields.GetValueOrDefault("OperationId"), out var operation) ? operation : null,
                        root.GetProperty("MessageTemplate").GetString() ?? "", fields);
                }
                catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException) { }
                if (item is not null) yield return item;
        }
    }
    private async Task<ConsoleKeyInfo> ReadKeyAsync(CancellationToken token)
    { while (!Console.KeyAvailable) await Task.Delay(50, token); return NavigationKey(Console.ReadKey(true)); }
    private static ConsoleKeyInfo NavigationKey(ConsoleKeyInfo key)
    {
        // ConPTY can provide printable input with Key=None. Ordinary terminals also retain KeyChar.
        char letter = char.ToUpperInvariant(key.KeyChar);
        return letter is >= 'A' and <= 'Z' && key.Modifiers == 0
            ? new(key.KeyChar, (ConsoleKey)letter, false, false, false) : key;
    }
    private async Task<string> PromptAsync(string caption, bool secret, CancellationToken token)
    {
        promptCancelled = false; Write(caption); var text = new StringBuilder();
        while (true)
        {
            var key = await ReadKeyAsync(token);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return text.ToString(); }
            if (key.Key == ConsoleKey.Escape) { promptCancelled = true; Console.WriteLine(); return ""; }
            if (key.Key == ConsoleKey.Backspace && text.Length > 0) { text.Length--; Console.Write("\b \b"); }
            else if (!char.IsControl(key.KeyChar) && text.Length < 16384) { text.Append(key.KeyChar); Console.Write(secret ? "*" : ConsoleText.Escape(key.KeyChar.ToString())); }
        }
    }
    private static int SafeHeight() { try { return Console.WindowHeight; } catch { return 25; } }
    private static int SafeWidth() { try { return Console.WindowWidth; } catch { return 80; } }
    private static string FormatRow(ManagementEvent item)
    {
        if (ManagementView.IsSql(item)) return $"{item.Timestamp:HH:mm:ss.fff} {ManagementView.Field(item, "DatabaseKey")} {ManagementView.Field(item, "Outcome")} {ManagementView.Field(item, "ElapsedMs")} ms {ManagementView.Field(item, "SafeCommand")}";
        if (item.EventId == 3100) return $"{item.Timestamp:HH:mm:ss.fff} {item.Operation}: {ManagementView.Field(item, "Stage")} {ManagementView.Field(item, "Outcome")} {ManagementView.Field(item, "ElapsedMs")} ms";
        return $"{item.Timestamp:HH:mm:ss.fff} {item.Level} {item.Message} {(ManagementView.Field(item, "RepeatCount") is { Length: > 0 } repeats ? "[x" + repeats + "]" : "")}";
    }
    private static void WriteDetail(string source)
    {
        string safe = ConsoleText.Escape(source);
        int width; try { width = Math.Max(20, Console.WindowWidth - 1); } catch { width = 80; }
        for (int offset = 0; offset < safe.Length; offset += width) Console.WriteLine(safe.Substring(offset, Math.Min(width, safe.Length - offset)));
    }
    private void Write(string text)
    {
        text = ConsoleText.Escape(text); // Removes ANSI/control bytes before terminal rendering.
        int width; try { width = Console.IsOutputRedirected ? 240 : Math.Max(20, Console.WindowWidth - 1); } catch { width = 80; }
        text = text.Length > width ? text[..Math.Max(1, width - 1)] + "…" : text;
        if (drawing is not null) drawing.Add(text);
        else { screenBuffer.Invalidate(); drawnMenu = null; Console.WriteLine(text); }
    }
    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath) || new FileInfo(SettingsPath).Length > 4096) return;
            var value = JsonSerializer.Deserialize<DisplaySettings>(File.ReadAllText(SettingsPath));
            if (value is not null && Enum.IsDefined(value.Preset))
            {
                view.Preset = value.Preset;
                view.ErrorsOnly = value.ErrorsOnly; view.ActiveOnly = value.ActiveOnly;
                view.DatabaseKey = value.DatabaseKey is "DS_user" or "DS_doc" or "DS_person" or "DS_buh" ? value.DatabaseKey : "";
                view.MinimumDuration = value.MinimumDuration is >= 0 and < double.PositiveInfinity ? value.MinimumDuration : null;
                view.OperationId = value.OperationId; view.Since = value.Since;
                view.MinimumLevel = value.MinimumLevel is "Verbose" or "Debug" or "Information" or "Warning" or "Error" or "Fatal" ? value.MinimumLevel : "Verbose";
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { notice = "Настройки консоли не загружены."; }
    }
    private void SaveSettings()
    {
        // Free-form search, component and draft values may contain raw secrets. Persist only bounded structured choices.
        try { Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!); File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new DisplaySettings(view.Preset, view.ErrorsOnly, view.ActiveOnly,
            view.DatabaseKey is "DS_user" or "DS_doc" or "DS_person" or "DS_buh" ? view.DatabaseKey : "", view.MinimumDuration, view.OperationId, view.Since, view.MinimumLevel))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice = "Настройки консоли не сохранены."; }
    }
    private sealed record DisplaySettings(ManagementPreset Preset, bool ErrorsOnly = false, bool ActiveOnly = false,
        string DatabaseKey = "", double? MinimumDuration = null, Guid? OperationId = null, DateTimeOffset? Since = null,
        string MinimumLevel = "Verbose");
}

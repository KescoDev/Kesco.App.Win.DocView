using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Неизменные начальные правила единственного пути сбора журналов DocView.</summary>
/// <remarks>Composition loads the bounded Logging section before WPF. No reload timer or dynamic sink activation.
/// Invalid settings yield safe defaults plus issue codes; raw configuration is never logged.</remarks>
public sealed record DocViewLoggingOptions
{
    /// <summary>Уровень по умолчанию и переопределения по самому длинному началу категории со стандартными именами уровней Microsoft.</summary>
    public IReadOnlyDictionary<string, LogLevel> Levels { get; init; } = new Dictionary<string, LogLevel> { { "Default", LogLevel.Information } };
    /// <summary>Локальный каталог рядом с исполняемым файлом, включая однофайловую поставку; командная строка и окружение могут переопределить.</summary>
    public string Directory { get; init; } = Path.Combine(AppContext.BaseDirectory, "logs");
    /// <summary>Разделение по размеру внутри каталогов дат; null явно сохраняет один неограниченный файл в день.</summary>
    public long? FileSizeLimitBytes { get; init; } = 10 * 1024 * 1024;
    /// <summary>Необязательный дополнительный предел частей в день; null сохраняет все части в пределах настроенных дней.</summary>
    public int? RetainedFileCount { get; init; }
    /// <summary>Число сохраняемых местных календарных дней, включая сегодня; очистка при открытии и смене дня без таймера.</summary>
    public int RetentionDays { get; init; } = 3;
    /// <summary>Исходная ограниченная локальная диагностика по умолчанию; false явно выбирает защищённые значения файлового журнала.</summary>
    public bool DisableAnonymization { get; init; } = true;
    /// <summary>Независимый признак интерфейса; отключение уведомлений не отключает допущенную запись ошибок.</summary>
    public bool ShowSqlNotifications { get; init; } = true;
    internal Guid ApplicationInstanceId { get; init; } = Guid.NewGuid();
    /// <summary>Явная диагностическая консоль запуска процесса с независимым порогом Debug и ограниченной очередью.</summary>
    public bool DebugConsole { get; init; }
    /// <summary>Ёмкость ожидающих событий; переполнение отбрасывает и считает события, не блокируя отправителей.</summary>
    public int QueueCapacity { get; init; } = 1024;
    /// <summary>Независимая необязательная очередь терминала; ёмкость файловой очереди не расходует.</summary>
    public int ConsoleQueueCapacity { get; init; } = 1024;
    /// <summary>Максимальное ожидаемое время завершения вне интерфейса; оставшиеся ошибки продолжают наблюдаться после истечения срока.</summary>
    public int ShutdownTimeoutSeconds { get; init; } = 5;
    /// <summary>Безопасные коды проблем без путей, значений и сообщений разбора.</summary>
    public IReadOnlyList<string> Issues { get; init; } = [];
    /// <summary>Необязательные явно включаемые рабочие уведомления; стендовая и начальная конфигурации не отправляют.</summary>
    public ProductionErrorMailOptions? ErrorMail { get; init; }

    /// <summary>Загружает appsettings.json/Logging и две явные переменные окружения без перебора учётных данных.</summary>
    public static DocViewLoggingOptions Load(string file, Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable; var options = new DocViewLoggingOptions(); var issues = new List<string>(); ErrorMailSettings? mail = null;
        try
        {
            if (File.Exists(file))
            {
                using var stream = File.OpenRead(file); if (stream.Length > 64 * 1024) throw new InvalidDataException();
                using var document = JsonDocument.Parse(stream, new() { MaxDepth = 8 }); var root = document.RootElement;
                RejectDuplicates(root);
                if (root.TryGetProperty("Logging", out var section))
                {
                    var settings = section.Deserialize<Settings>(new JsonSerializerOptions { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })
                        ?? throw new InvalidDataException();
                    if (settings.LogLevel is null) throw new InvalidDataException();
                    var levels = new Dictionary<string, LogLevel>(StringComparer.OrdinalIgnoreCase);
                    foreach (var pair in settings.LogLevel)
                    {
                        if (pair.Key.Length is < 1 or > 160 || levels.Count >= 32 || !TryLevel(pair.Value, out var level)) throw new InvalidDataException();
                        levels.Add(pair.Key, level);
                    }
                    if (!levels.ContainsKey("Default")) levels["Default"] = LogLevel.Information;
                    options = options with
                    {
                        Levels = levels,
                        FileSizeLimitBytes = settings.FileSizeLimitBytes,
                        RetainedFileCount = settings.RetainedFileCount,
                        RetentionDays = settings.RetentionDays,
                        DisableAnonymization = settings.DisableAnonymization,
                        QueueCapacity = settings.QueueCapacity,
                        ConsoleQueueCapacity = settings.ConsoleQueueCapacity,
                        ShutdownTimeoutSeconds = settings.ShutdownTimeoutSeconds
                    };
                    options.Validate();
                    mail = settings.ErrorMail;
                }
                if (root.TryGetProperty("SqlErrors", out var sql))
                {
                    var settings = sql.Deserialize<SqlSettings>(new JsonSerializerOptions { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })
                        ?? throw new InvalidDataException();
                    options = options with { ShowSqlNotifications = settings.ShowNotifications };
                }
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        { options = new(); mail = null; issues.Add("LoggingConfigurationInvalid"); }
        string? levelOverride = environment("DOCVIEW_LOG_LEVEL");
        if (!string.IsNullOrWhiteSpace(levelOverride))
        {
            if (TryLevel(levelOverride, out var level))
            { var levels = new Dictionary<string, LogLevel>(options.Levels, StringComparer.OrdinalIgnoreCase) { ["Default"] = level }; options = options with { Levels = levels }; }
            else issues.Add("LoggingLevelOverrideInvalid");
        }
        string? directoryOverride = environment("DOCVIEW_LOG_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(directoryOverride))
        {
            try { ValidateDirectory(directoryOverride); options = options with { Directory = Path.GetFullPath(directoryOverride) }; }
            catch (ArgumentException) { issues.Add("LoggingDirectoryOverrideInvalid"); }
        }
        BooleanOverride("DOCVIEW_LOG_DISABLE_ANONYMIZATION", value => options = options with { DisableAnonymization = value });
        BooleanOverride("DOCVIEW_SQL_SHOW_NOTIFICATIONS", value => options = options with { ShowSqlNotifications = value });
        string? retention = environment("DOCVIEW_LOG_RETENTION_DAYS");
        if (retention is not null)
        {
            if (int.TryParse(retention, out int days) && days is >= 1 and <= 3) options = options with { RetentionDays = days };
            else issues.Add("LoggingRetentionOverrideInvalid");
        }
        var resolved = ProductionErrorMailOptions.Resolve(mail, environment, out string? mailIssue);
        if (mailIssue is not null) issues.Add(mailIssue);
        return options with { Issues = issues.ToArray(), ErrorMail = resolved };
        void BooleanOverride(string name, Action<bool> apply)
        {
            string? value = environment(name); if (value is null) return;
            if (bool.TryParse(value, out bool enabled)) apply(enabled); else issues.Add(name + "Invalid");
        }
    }
    internal LogLevel MinimumFor(string category)
    {
        var minimum = Levels.GetValueOrDefault("Default", LogLevel.Information); int longest = -1;
        foreach (var pair in Levels) if (!pair.Key.Equals("Default", StringComparison.OrdinalIgnoreCase) && pair.Key.Length > longest && category.StartsWith(pair.Key, StringComparison.OrdinalIgnoreCase))
        { longest = pair.Key.Length; minimum = pair.Value; }
        return minimum;
    }
    /// <summary>Отклоняет неограниченные хранение, события, сроки и сетевые назначения до создания сборщика.</summary>
    public void Validate()
    {
        ValidateDirectory(Directory);
        if (Levels is null || FileSizeLimitBytes is < 4096 or > 128 * 1024 * 1024 || RetainedFileCount is < 1 or > 64 || RetentionDays is < 1 or > 3 ||
           QueueCapacity is < 1 or > 8192 || ConsoleQueueCapacity is < 1 or > 8192 || ShutdownTimeoutSeconds is < 1 or > 10 || Levels.Count is < 1 or > 32 ||
           Levels.Any(x => x.Key.Length is < 1 or > 160 || !Enum.IsDefined(x.Value))) throw new ArgumentException("Invalid bounded logging policy.");
    }
    internal static void ValidateDirectory(string directory)
    {
        if (directory is null || directory.Length is < 1 or > 1024 || !Path.IsPathFullyQualified(directory) || directory.StartsWith("\\\\", StringComparison.Ordinal) ||
            directory.StartsWith("//", StringComparison.Ordinal)) throw new ArgumentException("Logging requires an absolute local directory.");
        _ = Path.GetFullPath(directory);
    }
    internal static bool TryLevel(string? value, out LogLevel level)
    {
        level = default; return value is not null && value.Length <= 16 && !value.Any(char.IsDigit) && Enum.TryParse(value, true, out level) && Enum.IsDefined(level);
    }
    private static void RejectDuplicates(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            { if (!names.Add(property.Name)) throw new InvalidDataException(); RejectDuplicates(property.Value); }
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) RejectDuplicates(item);
    }
    private sealed record Settings
    {
        public Dictionary<string, string> LogLevel { get; init; } = new() { { "Default", "Information" } };
        public long? FileSizeLimitBytes { get; init; } = 10 * 1024 * 1024;
        public int? RetainedFileCount { get; init; }
        public int RetentionDays { get; init; } = 3;
        public bool DisableAnonymization { get; init; } = true;
        public int QueueCapacity { get; init; } = 1024;
        public int ConsoleQueueCapacity { get; init; } = 1024;
        public int ShutdownTimeoutSeconds { get; init; } = 5;
        public ErrorMailSettings? ErrorMail { get; init; }
    }
    private sealed record SqlSettings { public bool ShowNotifications { get; init; } = true; }
}

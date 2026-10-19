using System.Text.Json;

namespace DocView.Infrastructure;

/// <summary>Внутренняя конфигурация просмотра документа до интерфейса; намеренно не предоставляет переключателя меню и настроек.</summary>
/// <remarks>Reads at most 64 KiB from trusted appsettings.json at startup. No reload/polling timer. Missing config
/// leaves full-page caching disabled by the current user decision; malformed flags also disable it with safe issue codes. A valid environment override takes priority.
/// Explicit environment override
/// DOCVIEW_FULL_PAGE_CACHE_ENABLED accepts only true/false and never enumerates or logs other variables.</remarks>
public sealed record DocumentViewRuntimeOptions
{
    /// <summary>Разрешить надёжный ограниченный кэш полных страниц; неизвестное подтверждение адаптера всё равно означает промах.</summary>
    public bool FullPageCacheEnabled { get; init; }
    /// <summary>Безопасные коды проблем запасного поведения без значений конфигурации, путей и исключений разбора.</summary>
    public IReadOnlyList<string> Issues { get; init; } = [];
    /// <summary>Загружает внутренний признак JSON и необязательную переменную окружения до запуска WPF.</summary>
    public static DocumentViewRuntimeOptions Load(string file, Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable; bool enabled = false; var issues = new List<string>();
        try
        {
            if (File.Exists(file))
            {
                using var stream = File.OpenRead(file); if (stream.Length > 64 * 1024) throw new InvalidDataException();
                using var document = JsonDocument.Parse(stream, new() { MaxDepth = 8 });
                var sections = document.RootElement.EnumerateObject().Where(property => property.Name == "DocumentView").ToArray();
                if (sections.Length > 1) throw new InvalidDataException();
                if (sections.Length == 1)
                {
                    var section = sections[0].Value;
                    if (section.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
                    var flags = section.EnumerateObject().Where(property => property.Name == "FullPageCacheEnabled").ToArray();
                    if (flags.Length > 1 || flags.Length == 1 && flags[0].Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new InvalidDataException();
                    if (flags.Length == 1) enabled = flags[0].Value.GetBoolean();
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException)
        { enabled = false; issues.Add("InvalidDocumentViewConfiguration"); }
        string? overrideValue = environment("DOCVIEW_FULL_PAGE_CACHE_ENABLED");
        if (overrideValue is not null && !bool.TryParse(overrideValue, out enabled)) { enabled = false; issues.Add("InvalidFullPageCacheOverride"); }
        return new() { FullPageCacheEnabled = enabled, Issues = issues };
    }
}

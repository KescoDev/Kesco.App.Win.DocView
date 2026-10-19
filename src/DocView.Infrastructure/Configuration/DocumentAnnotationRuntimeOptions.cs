using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DocView.Infrastructure;

/// <summary>Фиксирует явно объявленную архивную кодировку Wang до создания рабочих процессов просмотра и редактора.</summary>
/// <remarks>Composition reads at most 64 KiB of local configuration before WPF starts. Missing configuration defaults
/// to strict UTF-8 with the worker's Windows-1251 text-error fallback. Explicit null/invalid profiles remain unknown. The same immutable
/// profile is lent to all renderer/editor lifetimes, with no live reload or cross-profile rendition reuse.
/// Values, paths and parser exception messages never enter returned diagnostic codes.</remarks>
public sealed record DocumentAnnotationRuntimeOptions
{
    /// <summary>Запрошенная кодовая страница; UTF-8 включает прежние правила запасного чтения, null сохраняет неизвестный текст без разбора.</summary>
    public int? SourceCodePage { get; init; } = 65001;
    /// <summary>Постоянные безопасные диагностические коды неверного JSON и единственной явно именованной переменной окружения.</summary>
    public IReadOnlyList<string> Issues { get; init; } = [];

    /// <summary>Читает ограниченный необязательный раздел JSON, затем явную переменную окружения; без общей регистрации кодировок и перебора окружения.</summary>
    public static DocumentAnnotationRuntimeOptions Load(string file, Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        int? codePage = 65001; var issues = new List<string>();
        try
        {
            if (File.Exists(file))
            {
                using var stream = File.OpenRead(file);
                if (stream.Length > 64 * 1024) throw new InvalidDataException();
                using var document = JsonDocument.Parse(stream, new() { MaxDepth = 8 });
                var sections = document.RootElement.EnumerateObject().Where(property => property.Name == "DocumentAnnotations").ToArray();
                if (sections.Length > 1) throw new InvalidDataException();
                if (sections.Length == 1)
                {
                    var section = sections[0].Value;
                    if (section.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
                    var profiles = section.EnumerateObject().Where(property => property.Name == "SourceCodePage").ToArray();
                    if (profiles.Length > 1) throw new InvalidDataException();
                    if (profiles.Length == 1 && profiles[0].Value.ValueKind != JsonValueKind.Null)
                    {
                        var value = profiles[0].Value;
                        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int parsed) || !Supported(parsed))
                            throw new InvalidDataException();
                        codePage = parsed;
                    }
                    else if (profiles.Length == 1) codePage = null;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException)
        { codePage = null; issues.Add("InvalidAnnotationConfiguration"); }
        string? configured = environment("DOCVIEW_ANNOTATION_SOURCE_CODE_PAGE");
        if (configured is not null)
        {
            if (configured.Length is > 0 and <= 5 && int.TryParse(configured, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && Supported(parsed))
                codePage = parsed;
            else { codePage = null; issues.Add("InvalidAnnotationCodePageOverride"); }
        }
        return new() { SourceCodePage = codePage, Issues = issues.ToArray() };
    }

    /// <summary>Соответствует явной доступности поставщика рабочего процесса без подстановки Encoding.Default и общей регистрации поставщиков.</summary>
    private static bool Supported(int codePage)
    {
        if (codePage is <= 0 or > ushort.MaxValue) return false;
        if (codePage == 65001) return true;
        try { return CodePagesEncodingProvider.Instance.GetEncoding(codePage) is not null; }
        catch (ArgumentException) { return false; }
    }
}

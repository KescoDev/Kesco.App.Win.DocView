using DocView.Browser.Contracts;

namespace DocView.Infrastructure;

/// <summary>Неизменная маршрутизация форм; Legacy — совместимое значение стенда по умолчанию, Chromium выбирается явно.</summary>
/// <remarks>Composition reads the bounded environment engine mapping once. Optional strict origin checks,
/// no engine changes during redirects and no executable paths accepted from a page. Unknown values fail closed.</remarks>
public sealed class BrowserCompatibilityConfiguration
{
    private readonly HashSet<string> allowedOrigins;
    private readonly Dictionary<string, ElectronicFormBrowserEngine> engines;

    private BrowserCompatibilityConfiguration(HashSet<string> allowedOrigins,
        Dictionary<string, ElectronicFormBrowserEngine> engines)
    { this.allowedOrigins = allowedOrigins; this.engines = engines; }

    /// <summary>Читает записи origin=Chromium и origin=Legacy через точку с запятой; пустое значение означает Legacy.</summary>
    public static BrowserCompatibilityConfiguration FromEnvironment(IReadOnlySet<string> allowedOrigins) =>
        Parse(Environment.GetEnvironmentVariable("DOCVIEW_WEB_FORM_ENGINES"), allowedOrigins);

    /// <summary>Фиксирует точные источники по схеме, узлу и порту без удержания изменяемых наборов вызывающей стороны.</summary>
    public static BrowserCompatibilityConfiguration Parse(string? mapping, IReadOnlySet<string> allowedOrigins)
    {
        ArgumentNullException.ThrowIfNull(allowedOrigins);
        if (allowedOrigins.Count > 16 || allowedOrigins.Any(x => !BrowserOrigins.IsOrigin(x)) ||
            mapping?.Length > 8192)
            throw new InvalidOperationException("Invalid electronic form browser configuration.");
        var captured = new HashSet<string>(allowedOrigins, StringComparer.Ordinal);
        var entries = new Dictionary<string, ElectronicFormBrowserEngine>(StringComparer.Ordinal);
        foreach (string entry in (mapping ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = entry.LastIndexOf('=');
            if (separator < 1 || !BrowserOrigins.IsOrigin(entry[..separator]))
                throw new InvalidOperationException("Invalid electronic form browser mapping.");
            var engine = entry[(separator + 1)..] switch
            {
                "Chromium" => ElectronicFormBrowserEngine.Chromium,
                "Legacy" => ElectronicFormBrowserEngine.Legacy,
                _ => throw new InvalidOperationException("Unknown electronic form browser engine.")
            };
            if (!entries.TryAdd(entry[..separator], engine) || entries.Count > 16)
                throw new InvalidOperationException("Duplicate or oversized electronic form browser mapping.");
        }
        return new(captured, entries);
    }

    /// <summary>Отклоняет запрещённый переход до выбора движка, включая сопоставления вне AllowedOrigins.</summary>
    public ElectronicFormBrowserEngine EngineFor(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!BrowserOrigins.AllowsNavigation(address.AbsoluteUri, allowedOrigins))
            throw new BrowserProcessException("Адрес веб-формы не разрешён настройками.");
        return engines.GetValueOrDefault(BrowserOrigins.Origin(address), ElectronicFormBrowserEngine.Legacy);
    }

    /// <summary>Выбирает только установленные соседние процессы из доверенного пути Chromium, заданного сборкой зависимостей.</summary>
    /// <remarks>Missing Legacy never silently falls back to Chromium. Selection applies to the initial form only;
    /// the chosen host is responsible for denying redirects/resources outside its captured origin set.</remarks>
    public string SelectExecutable(Uri address, string chromiumExecutable)
    {
        return Executable(EngineFor(address), chromiumExecutable);
    }

    /// <summary>Направляет заново разрешённый шаблон документа; ненастроенные источники сохраняют прежний движок MSHTML.</summary>
    public ElectronicFormBrowserEngine EngineForDocument(Uri address)
    {
        if (!BrowserOrigins.IsHttp(address) || address.AbsoluteUri.Length > 4096 ||
            !BrowserOrigins.IsOrigin(BrowserOrigins.Origin(address)))
            throw new BrowserProcessException("Некорректный адрес электронной формы.");
        return engines.GetValueOrDefault(BrowserOrigins.Origin(address), ElectronicFormBrowserEngine.Legacy);
    }

    /// <summary>Выбирает установленные процессы для маршрута документа без расширения прав выбора.</summary>
    public string SelectDocumentExecutable(Uri address, string chromiumExecutable) => Executable(EngineForDocument(address), chromiumExecutable);

    private static string Executable(ElectronicFormBrowserEngine engine, string chromiumExecutable)
    {
        string chromium = Path.GetFullPath(chromiumExecutable);
        if (engine == ElectronicFormBrowserEngine.Chromium) return chromium;
        string installedRoot = Directory.GetParent(Path.GetDirectoryName(chromium)!)?.FullName
            ?? throw new BrowserProcessException("Некорректная установка встроенного браузера.");
        string legacy = Path.Combine(installedRoot, "LegacyBrowserHost", "DocView.Browser.LegacyHost.exe");
        if (!File.Exists(legacy))
            throw new BrowserProcessException("Временный браузер электронных форм не установлен.");
        return legacy;
    }
}

/// <summary>Выбор совместимости только инфраструктуры; Domain и Application не используют перечисление движков.</summary>
public enum ElectronicFormBrowserEngine
{
    /// <summary>Неизменный движок браузера и выбора по умолчанию.</summary>
    Chromium,
    /// <summary>Временный явно сопоставленный собственный процесс MSHTML; приёмка исполнения и безопасности проводится отдельно.</summary>
    Legacy
}

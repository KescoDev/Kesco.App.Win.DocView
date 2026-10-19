using System.Text;

namespace DocView.Imaging.Contracts;

/// <summary>Закрытая команда наблюдения и условной замены всего каталога; непрозрачные метаданные не становятся рабочей диагностикой.</summary>
/// <remarks>The trusted parent owns business mapping. NULL expected digest requires an absent catalog.
/// RequestId correlates one process exchange, not a replay/idempotency key or native save permission.</remarks>
public sealed record PrivateStandCatalogRequest(string Root, string Action, Guid RequestId,
    string? PayloadBase64 = null, string? ExpectedSha256 = null, int Version = 1)
{
    /// <summary>Исключает закрытые корень, значения каталога и хеш из случайного форматирования.</summary>
    public override string ToString() => nameof(PrivateStandCatalogRequest);
}

/// <summary>Точное непрозрачное наблюдение либо подтверждение из замкнутого набора; ошибка ввода-вывода не означает откат записи.</summary>
public sealed record PrivateStandCatalogReply(Guid RequestId, string? PayloadBase64 = null, string? Sha256 = null,
    bool Written = false, string? Error = null, int Version = 1)
{
    /// <summary>Исключает значения каталога и хеш из случайного журнала.</summary>
    public override string ToString() => nameof(PrivateStandCatalogReply);
}

/// <summary>Технические ограничения и узкая область владения отдельных метаданных сохранения, независимые от SQL и кодеков изображений.</summary>
public static class PrivateStandCatalogProtocol
{
    /// <summary>Предел всего закрытого каталога; крупные байты документов не попадают в хранилище.</summary>
    public const int MaximumPayloadBytes = 2 * 1024 * 1024;
    /// <summary>Ограниченные команда и ответ base64 плюс закрытый корень и скалярные накладные расходы.</summary>
    public const int MaximumMessageBytes = 4 * 1024 * 1024;
    /// <summary>Прерванные временные файлы остаются подтверждениями; автоматически ради свободного места не удаляются.</summary>
    public const int MaximumTemporaryFiles = 32;
    /// <summary>Точная буквальная отметка владения корнем, отдельная от журналов и артефактов сохранения без персональных данных.</summary>
    public const string Marker = "DOCVIEW-SAVE-SIMULATOR-CATALOG-v1";

    /// <summary>Закрытое хранилище метаданных пользователя, независимое от приложения, журналов и общего файлового архива.</summary>
    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "SaveSimulator");

    /// <summary>Разрешает только закрытое место по умолчанию либо точный тестовый каталог TEMP; относительные, сетевые и произвольные каталоги приложения запрещены.</summary>
    public static string ValidateRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Length > 2048 || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException("Invalid private simulator catalog scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetFullPath(DefaultRoot)), comparison)) return full;
        string name = Path.GetFileName(full), prefix = "docview-save-simulator-";
        if (string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), comparison) &&
            name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out var id) && id != Guid.Empty) return full;
        throw new ArgumentException("Private simulator catalog root is outside its owned scope.");
    }

    /// <summary>Отклоняет неподдерживаемые действие и версию, неверную структуру данных и противоречивые поля наблюдения и записи.</summary>
    public static void Validate(PrivateStandCatalogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request); _ = ValidateRoot(request.Root);
        if (request.Version != 1 || request.RequestId == Guid.Empty || request.Action is not ("Read" or "Write") ||
            request.Action == "Read" && (request.PayloadBase64 is not null || request.ExpectedSha256 is not null) ||
            request.Action == "Write" && (request.PayloadBase64 is null || !IsDigest(request.ExpectedSha256, allowNull: true)))
            throw new ArgumentException("Invalid private catalog command.");
        if (request.Action == "Write") ValidatePayloadShape(request.PayloadBase64!);
    }

    /// <summary>Декодирует одни ограниченные непрозрачные данные; возвращённый массив принадлежит вызывающей стороне и не журналируется.</summary>
    public static byte[] DecodePayload(string payload)
    {
        ValidatePayloadShape(payload);
        var bytes = Convert.FromBase64String(payload);
        if (bytes.Length is < 1 or > MaximumPayloadBytes) throw new InvalidDataException("Invalid private catalog payload size.");
        return bytes;
    }

    /// <summary>Проверяет постоянное представление хеша; это подтверждение одновременных изменений, а не идентификатор документа.</summary>
    public static bool IsDigest(string? value, bool allowNull = false) => value is null ? allowNull : value.Length == 64 && value.All(char.IsAsciiHexDigit);

    /// <summary>Ограничивает base64 до выделения памяти и отклоняет пробелы и расширение JSON за пределы ASCII.</summary>
    private static void ValidatePayloadShape(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Length < 4 || payload.Length > (MaximumPayloadBytes + 2) / 3 * 4 || payload.Length % 4 != 0 ||
            payload.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('+' or '/' or '=')))
            throw new InvalidDataException("Invalid private catalog encoding.");
    }
}

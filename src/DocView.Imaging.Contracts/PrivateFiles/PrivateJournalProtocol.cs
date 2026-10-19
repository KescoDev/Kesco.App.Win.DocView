namespace DocView.Imaging.Contracts;

/// <summary>Закрытая операция файла только с метаданными; предметные записи остаются непрозрачными изолированному рабочему процессу документов.</summary>
/// <remarks>Only a trusted parent uses framed stdin. Root and JSON never appear in CLI/stdout diagnostics.
/// ExpectedSha256 is conditional filesystem evidence, not server idempotency or content-save authority.</remarks>
public sealed record PrivateJournalRequest(string Root, string Action, Guid OperationId, string? Record = null,
    string? ExpectedSha256 = null, bool Terminal = false, int Maximum = 0, int Version = 1);

/// <summary>Ограниченные закрытые запись и подтверждение; ошибки — замкнутые коды без путей, содержимого и сообщений исключений.</summary>
public sealed record PrivateJournalReply(Guid OperationId, string? Record = null, PrivateJournalRecord[]? Records = null,
    bool Written = false, string? Error = null, int Version = 1);

/// <summary>Непрозрачная ожидающая запись, привязанная к имени файла GUID; родитель дополнительно проверяет предметную идентичность.</summary>
public sealed record PrivateJournalRecord(Guid OperationId, string Record);

/// <summary>Технические область и пределы памяти, общие для рабочего процесса и транспорта журнала.</summary>
public static class PrivateJournalProtocol
{
    /// <summary>Одна скалярная запись фазы JSON без байтов документа.</summary>
    public const int MaximumRecordBytes = 8192;
    /// <summary>Одна пакетная команда с экранированием и доверенным корнем.</summary>
    public const int MaximumRequestBytes = 32768;
    /// <summary>Не более 256 ожидающих скалярных записей, включая накладные расходы экранирования JSON.</summary>
    public const int MaximumReplyBytes = 4 * 1024 * 1024;
    /// <summary>Ограниченный допуск восстановления и хранения; завершённые записи хранятся отдельно.</summary>
    public const int MaximumPending = 256;
    /// <summary>Буквальный контракт владения данного изолированного хранилища метаданных.</summary>
    public const string Marker = "DOCVIEW-SAVE-JOURNAL-v1";

    /// <summary>Закрытое место текущего пользователя по умолчанию, независимое от каталогов приложения и журналов.</summary>
    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "SaveJournal");

    /// <summary>Разрешает только место пользователя по умолчанию либо уникальный тестовый каталог TEMP; сетевые, относительные и произвольные каталоги приложения запрещены.</summary>
    public static string ValidateRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Length > 2048 || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException("Invalid private journal scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetFullPath(DefaultRoot)), comparison)) return full;
        string name = Path.GetFileName(full), prefix = "docview-save-journal-";
        if (string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), comparison) &&
            name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out var id) && id != Guid.Empty)
            return full;
        throw new ArgumentException("Private journal root is outside its owned scope.");
    }

    /// <summary>Отклоняет неизвестные версии и действия и противоречивые данные до изменения файловой системы.</summary>
    public static void Validate(PrivateJournalRequest request)
    {
        ArgumentNullException.ThrowIfNull(request); _ = ValidateRoot(request.Root);
        bool hash = request.ExpectedSha256 is null || request.ExpectedSha256.Length == 64 && request.ExpectedSha256.All(char.IsAsciiHexDigit);
        bool valid = request.Action switch
        {
            "Read" => request.OperationId != Guid.Empty && request.Record is null && request.ExpectedSha256 is null && !request.Terminal && request.Maximum == 0,
            "Write" => request.OperationId != Guid.Empty && request.Record is not null &&
                System.Text.Encoding.UTF8.GetByteCount(request.Record) is > 0 and <= MaximumRecordBytes && hash && request.Maximum == 0,
            "Pending" => request.OperationId == Guid.Empty && request.Record is null && request.ExpectedSha256 is null &&
                !request.Terminal && request.Maximum is > 0 and <= MaximumPending,
            _ => false
        };
        if (request.Version != 1 || !valid) throw new ArgumentException("Invalid private journal command.");
    }
}

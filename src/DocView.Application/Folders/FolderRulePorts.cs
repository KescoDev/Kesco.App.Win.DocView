using DocView.Domain;

namespace DocView.Application;

/// <summary>Разрешённое ограниченное чтение правил для списка и редактора; снимки отделены и не дают права записи.</summary>
public interface IFolderRuleReader
{
    /// <summary>Null означает недоступное назначение; пустая страница означает видимую папку без правил.</summary>
    Task<FolderRulePage?> ReadAsync(WorkFolderKey destination, PageRequest page, CancellationToken token);
}

/// <summary>Граница создания, чтения, изменения и удаления отдельно от выполнения; исходная запись следует за проверкой версий и прав без обещания атомарного сравнения с заменой.</summary>
public interface IFolderRuleWriter
{
    /// <summary>Сохраняет без применения. Null в исходной записи означает создание; иначе предварительная проверка чтением сравнивает все зафиксированные поля.</summary>
    Task<FolderRuleWriteResult> SaveAsync(WorkFolderKey destination, FolderRuleDefinition definition,
        FolderRuleSnapshot? original, CancellationToken token);
    /// <summary>Предварительно проверяет зафиксированный набор, затем удаляет в исходном порядке; ошибка может сохранить независимо проверенную начальную часть.</summary>
    Task<FolderRuleDeleteResult> DeleteRulesAsync(IReadOnlyList<FolderRuleSnapshot> originals, CancellationToken token);
}

/// <summary>Граница ручной сортировки; сохранение и серверная доставка сообщений — разные операции.</summary>
public interface IFolderRuleApplication
{
    /// <summary>Читает количества без изменения принадлежности; поставщик выдаёт не более 100 пробных идентификаторов.</summary>
    Task<FolderRulePreview> PreviewAsync(FolderRuleApplyRequest request, CancellationToken token);
    /// <summary>Применяет однократно через исходную границу поставщика; отсутствие точного подтверждения перехода имеет отдельный результат.</summary>
    Task<FolderRuleApplyResult> ApplyAsync(FolderRuleApplyRequest request, CancellationToken token);
}

/// <summary>Безопасная ошибка зависимости со ссылкой связи; не раскрывает SQL, строки соединения и текст правила.</summary>
public sealed class FolderRuleException : Exception
{
    /// <summary>Признак возможного изменения состояния правил исходной командой; не доказательство отката.</summary>
    public bool MayHaveChangedRules { get; }
    /// <summary>Число нормально подтверждённых отдельных удалений, независимо проверенных до ошибки.</summary>
    public int VerifiedDeleted { get; }
    /// <summary>Создаёт безопасный результат без текста правила, SQL и данных исключения драйвера.</summary>
    public FolderRuleException(string operationId, bool mayHaveChangedRules = false, int verifiedDeleted = 0)
        : base($"Операция правил папки не подтверждена. Проверено удалений: {verifiedDeleted}. Обновите список. Код: {operationId}.")
    {
        if (verifiedDeleted is < 0 or > 200 || verifiedDeleted > 0 && !mayHaveChangedRules)
            throw new ArgumentException("Invalid rule failure prefix.");
        MayHaveChangedRules = mayHaveChangedRules; VerifiedDeleted = verifiedDeleted;
    }
}

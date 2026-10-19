using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходные предложения недавних лиц PersonBlock, поиск видимых имён и явное изменение недавнего использования.</summary>
/// <remarks>The full external PersonDialog is a separate interaction. Reads never mutate recents; Remember is
/// called only after explicit choice, even if the parent criterion is later cancelled. Providers enforce actual
/// operator identity and access. Unknown write outcome must surface and is never automatically retried.</remarks>
public interface ISearchPersonDirectory
{
    /// <summary>Выдаёт страницы недавних лиц только фактического оператора по исходным правилам совпадения начала слов.</summary>
    Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token);
    /// <summary>Разрешает не более 100 видимых выбранных идентификаторов по разрешённому справочнику лиц, а не только недавним.</summary>
    Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token);
    /// <summary>Записывает один явный выбор в собственной транзакции; true подтверждает фиксацию в текущем списке недавних, false означает недоступность.</summary>
    Task<bool> RememberSearchPersonAsync(int id, CancellationToken token);
}

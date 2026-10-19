using System.Globalization;

namespace DocView.Domain;

/// <summary>Исходная настройка закрепления в области владельца; канонические новые значения сохраняют существующий контракт ASCII на 1000 байт.</summary>
/// <remarks>Legacy integer formatting is accepted on read. Malformed tokens remain in the original snapshot,
/// produce an explicit diagnostic and block edits (DIV-037); valid visible IDs still load. Missing/inaccessible
/// documents are retained until explicit removal. The raw source is preserved for compare-and-swap.</remarks>
public sealed class PinnedDocumentSettings
{
    /// <summary>Точное сохранённое значение, независимое от сортировки отображения и доступности справочника.</summary>
    public string Original {get;}
    /// <summary>Уникальные положительные идентификаторы документов в сохранённом порядке; вызывающая сторона не может менять набор.</summary>
    public IReadOnlyList<int> DocumentIds {get;}
    /// <summary>Оригинал содержит неверные или неположительные идентификаторы; запись не должна незаметно отбрасывать их.</summary>
    public bool HasMalformedTokens {get;}
    /// <summary>Читает положительные идентификаторы прежнего формата, сохраняя повреждённые элементы для явной диагностики.</summary>
    public PinnedDocumentSettings(string original)
    {
        if(original is null||original.Length>1000)throw new ArgumentException("Invalid pinned document setting.");
        var ids=new List<int>();foreach(string token in original.Length==0?[]:original.Split(','))
        {
            if(token.Length==0)continue;
            if(!int.TryParse(token,NumberStyles.Integer,CultureInfo.InvariantCulture,out int id)||id<=0){HasMalformedTokens=true;continue;}
            if(!ids.Contains(id))ids.Add(id);
        }
        Original=original;DocumentIds=ids.AsReadOnly();
    }
    /// <summary>Создаёт явную правку; ограничение хранения перепроверяется перед любой записью.</summary>
    public PinnedDocumentSettings With(int documentId,bool present)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        if(HasMalformedTokens)throw new InvalidOperationException("Malformed pinned settings must be diagnosed before editing.");
        if(DocumentIds.Contains(documentId)==present)return this;
        var ids=DocumentIds.Where(x=>present||x!=documentId).ToList();if(present)ids.Add(documentId);return new(string.Join(',',ids));
    }
    /// <summary>Защищает запись слоя приложения и прямую запись поставщика: повреждённый оригинал требует диагностики, изменённые значения должны быть каноническими.</summary>
    public static void ValidateEdit(PinnedDocumentSettings value,PinnedDocumentSettings expected)
    {
        ArgumentNullException.ThrowIfNull(value);ArgumentNullException.ThrowIfNull(expected);
        if(value.HasMalformedTokens||expected.HasMalformedTokens||value.Original!=expected.Original&&value.Original!=string.Join(',',value.DocumentIds))
            throw new ArgumentException("Pinned settings cannot be silently repaired or saved with invalid formatting.");
    }
}

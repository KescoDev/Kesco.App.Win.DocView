using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Одна ограниченная страница метаданных отдельного выбора цели без декодированных страниц и файловых полномочий.</summary>
public sealed record DocumentSaveTargetPage(ImmutableArray<DocumentPropertySnapshot> Documents, int Offset, bool HasMore);

/// <summary>Интерфейс текущих метаданных каталога для отдельного выбора цели; ответственность за проверку доступа остаётся у поставщиков.</summary>
/// <remarks>Calls are finite, cancellable reads. A chosen caption/ID or list row never grants save or deletion
/// authority; acceptance and mutation independently reread full origin/property/image/main facts.</remarks>
public interface IDocumentSaveTargetCatalog
{
    /// <summary>Читает не более 32 строк документов по запрошенному смещению без загрузки списков изображений и байтов.</summary>
    Task<DocumentSaveTargetPage> ReadPageAsync(DocumentReadContext origin, int offset, CancellationToken token);
    /// <summary>Читает полные текущие сведения только выбранного документа, не декодируя его изображения.</summary>
    Task<DocumentMergeFacts?> ReadTargetAsync(DocumentReadContext origin, int documentId, CancellationToken token);
}

/// <summary>Точный снимок выбранных документа и изображения; вызывающая сторона обязана перепроверить его перед открытием или изменением текущего содержимого.</summary>
/// <remarks>Owned by the standalone desktop selection state, separate from the one unresolved operation handle.
/// It has no paths, output leases, provider tokens or guessed originating save receipt.</remarks>
public sealed record DocumentSaveTargetSelection(DocumentMergeFacts Facts, int ImageId)
{
    /// <summary>Проверяет структуру и принадлежность; не устанавливает текущие права и полномочия поставщика.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Facts); Facts.Validate();
        if (ImageId <= 0 || !Facts.Images.Any(image => image.ImageId == ImageId))
            throw new ArgumentException("Selected image is absent from captured document.");
    }
    /// <summary>Исключает закрытые реквизиты и снимки из случайной диагностики.</summary>
    public override string ToString() => nameof(DocumentSaveTargetSelection);
}
